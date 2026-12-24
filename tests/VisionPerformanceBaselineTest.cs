using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Godot;

/// <summary>
/// Compares allocating and reused-scratch Vision calculations against the authored TestArena geometry.
/// This is a repeatable calculation-level A/B benchmark, not a full Host frame benchmark.
/// </summary>
public partial class VisionPerformanceBaselineTest : Node2D
{
    private const int WarmupRefreshes = 10;
    private const int MeasuredRefreshes = 100;
    private const double HostRefreshIntervalSeconds = 0.1;

    private readonly VisionOccluderSource _occluderSource = new();
    private readonly VisibilityPolygonScratch _calculatorScratch = new();

    private Node2D _arenaRoot = null!;
    private VisionProfile _profile = null!;
    private bool _started;

    private readonly struct ObserverSample
    {
        public Vector2 Position { get; }
        public Vector2 Facing { get; }

        public ObserverSample(Vector2 position, Vector2 facing)
        {
            Position = position;
            Facing = facing;
        }
    }

    public override void _Ready()
    {
        try
        {
            PackedScene arenaScene = GD.Load<PackedScene>("res://scenes/arena/test_arena.tscn")
                ?? throw new InvalidOperationException("Could not load the authored TestArena scene.");
            _arenaRoot = arenaScene.Instantiate<Node2D>();
            AddChild(_arenaRoot);

            _profile = GD.Load<VisionProfile>("res://resources/vision/default.tres")
                ?? throw new InvalidOperationException("Could not load the default VisionProfile.");

            if (!_profile.TryValidate(out string profileError))
            {
                throw new InvalidOperationException($"Default VisionProfile is invalid: {profileError}");
            }

            if (!_occluderSource.Initialize(_arenaRoot, out string geometryError))
            {
                throw new InvalidOperationException(geometryError);
            }

            SetPhysicsProcess(true);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        SetPhysicsProcess(false);

        try
        {
            RunBenchmark();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    public override void _ExitTree()
    {
        _occluderSource.Clear();
    }

    private void RunBenchmark()
    {
        IReadOnlyList<Vector2> initialVertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        if (_occluderSource.ShapeCount < 20 || initialVertices.Count < 64)
        {
            throw new InvalidOperationException(
                $"TestArena is not a representative Vision map: shapes={_occluderSource.ShapeCount}, corners={initialVertices.Count}.");
        }

        ObserverSample[] oneVsOneObservers = CreateOneVsOneObservers();
        ObserverSample[] maximumObservers = CreateMaximumLoadObservers();
        PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;

        ScenarioResult oneVsOne = MeasureScenario(
            "1v1",
            playerObservers: 2,
            spectatorObservers: 0,
            observers: oneVsOneObservers,
            spaceState: spaceState,
            optimizedFirst: false);

        ScenarioResult maximumLoad = MeasureScenario(
            "12 Players + 6 Spectators",
            playerObservers: 12,
            spectatorObservers: 6,
            observers: maximumObservers,
            spaceState: spaceState,
            optimizedFirst: true);

        object report = new
        {
            SchemaVersion = 2,
            Commit = OS.GetEnvironment("ONLINEGAME_PROFILE_COMMIT"),
            Platform = OS.GetName(),
            ProcessorCount = OS.GetProcessorCount(),
            RefreshIntervalSeconds = HostRefreshIntervalSeconds,
            WarmupRefreshes = WarmupRefreshes,
            MeasuredRefreshes = MeasuredRefreshes,
            VisionProfile = new
            {
                _profile.VisionRadius,
                _profile.FieldOfViewDegrees,
                _profile.RayCount,
                _profile.OccluderCollisionMask
            },
            TestArena = new
            {
                OccluderShapeCount = _occluderSource.ShapeCount,
                OccluderCornerCount = initialVertices.Count
            },
            Scenarios = new[] { oneVsOne, maximumLoad },
            MeasurementNotes = new[]
            {
                "Each refresh reads cached map shape transforms, then calculates one polygon per simulated observer using the production calculator.",
                "Baseline uses newly allocated temporary lists; ReusedScratch uses benchmark-owned candidate scratch lists that are not wired into production. Both variants use the same geometry, inputs and physics ray-query path.",
                "Before timing each scenario, every observer output is compared for matching polygon point count, point order/coordinates and ray-query count.",
                "The returned polygon array is intentionally still allocated because VisionFrame retains it; this experiment reuses only temporary calculation lists.",
                "The maximum scenario models 12 Player observers plus 6 Spectator observers; Spectators reuse six live Player target poses, matching the current observer-selection model.",
                "Managed allocations are measured on the benchmark thread with GC.GetAllocatedBytesForCurrentThread; native Godot allocations are not included.",
                "Elapsed time covers corner projection plus polygon construction and physics ray queries. It excludes Host recipient filtering, frame-vs-Avatar tests, replication writes, rendering and ENet."
            }
        };

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        GD.Print($"VISION_PERFORMANCE_AB: {json}");

        string outputPath = OS.GetEnvironment("ONLINEGAME_VISION_PROFILE_OUTPUT");
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            string fullPath = Path.GetFullPath(outputPath);
            string? outputDirectory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            File.WriteAllText(fullPath, json);
            GD.Print($"VISION_PERFORMANCE_ARTIFACT: {fullPath}");
        }

        GD.Print(
            $"VISION_PERFORMANCE_AB_PASS: mapShapes={_occluderSource.ShapeCount}; mapCorners={initialVertices.Count}; "
            + $"1v1 baseline={oneVsOne.Baseline.AverageRefreshMilliseconds:0.000}ms scratch={oneVsOne.ReusedScratch.AverageRefreshMilliseconds:0.000}ms; "
            + $"max baseline={maximumLoad.Baseline.AverageRefreshMilliseconds:0.000}ms scratch={maximumLoad.ReusedScratch.AverageRefreshMilliseconds:0.000}ms.");
        GetTree().Quit();
    }

    private ScenarioResult MeasureScenario(
        string name,
        int playerObservers,
        int spectatorObservers,
        ObserverSample[] observers,
        PhysicsDirectSpaceState2D spaceState,
        bool optimizedFirst)
    {
        if (observers.Length != playerObservers + spectatorObservers)
        {
            throw new InvalidOperationException(
                $"Scenario '{name}' observer count does not match its Player/Spectator counts.");
        }

        AssertEquivalentOutputs(observers, spaceState);

        MeasurementResult baseline;
        MeasurementResult reusedScratch;
        if (optimizedFirst)
        {
            reusedScratch = MeasureVariant(observers, spaceState, _calculatorScratch);
            baseline = MeasureVariant(observers, spaceState, scratch: null);
        }
        else
        {
            baseline = MeasureVariant(observers, spaceState, scratch: null);
            reusedScratch = MeasureVariant(observers, spaceState, _calculatorScratch);
        }

        return new ScenarioResult
        {
            Name = name,
            PlayerObservers = playerObservers,
            SpectatorObservers = spectatorObservers,
            TotalObservers = observers.Length,
            PolygonResultsEquivalent = true,
            Baseline = baseline,
            ReusedScratch = reusedScratch
        };
    }

    private void AssertEquivalentOutputs(
        ObserverSample[] observers,
        PhysicsDirectSpaceState2D spaceState)
    {
        IReadOnlyList<Vector2> vertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);

        foreach (ObserverSample observer in observers)
        {
            Vector2[] baselinePolygon = VisibilityPolygonCalculator.Calculate(
                spaceState,
                observer.Position,
                observer.Facing,
                _profile.VisionRadius,
                _profile.FieldOfViewDegrees,
                _profile.RayCount,
                _profile.OccluderCollisionMask,
                vertices,
                null,
                out int baselineRayQueries);

            Vector2[] scratchPolygon = VisibilityPolygonCalculator.Calculate(
                spaceState,
                observer.Position,
                observer.Facing,
                _profile.VisionRadius,
                _profile.FieldOfViewDegrees,
                _profile.RayCount,
                _profile.OccluderCollisionMask,
                vertices,
                null,
                _calculatorScratch,
                out int scratchRayQueries);

            if (baselineRayQueries != scratchRayQueries
                || baselinePolygon.Length != scratchPolygon.Length)
            {
                throw new InvalidOperationException(
                    $"Scratch output differs for observer ({observer.Position}): baseline rays/points={baselineRayQueries}/{baselinePolygon.Length}, scratch={scratchRayQueries}/{scratchPolygon.Length}.");
            }

            for (int pointIndex = 0; pointIndex < baselinePolygon.Length; pointIndex++)
            {
                if (baselinePolygon[pointIndex].DistanceSquaredTo(scratchPolygon[pointIndex]) > 0.000001f)
                {
                    throw new InvalidOperationException(
                        $"Scratch polygon differs at point {pointIndex} for observer ({observer.Position}).");
                }
            }
        }
    }

    private MeasurementResult MeasureVariant(
        ObserverSample[] observers,
        PhysicsDirectSpaceState2D spaceState,
        VisibilityPolygonScratch? scratch)
    {
        for (int index = 0; index < WarmupRefreshes; index++)
        {
            RunRefresh(observers, spaceState, scratch, out _, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        int gen0Before = GC.CollectionCount(0);
        double[] refreshMilliseconds = new double[MeasuredRefreshes];
        long totalManagedAllocatedBytes = 0;
        long totalRayQueries = 0;
        long totalPolygonPoints = 0;
        int maximumRayQueriesPerObserver = 0;

        for (int refresh = 0; refresh < MeasuredRefreshes; refresh++)
        {
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            long startedAt = Stopwatch.GetTimestamp();

            RunRefresh(
                observers,
                spaceState,
                scratch,
                out int refreshRayQueries,
                out int refreshPolygonPoints);

            refreshMilliseconds[refresh] = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            totalManagedAllocatedBytes +=
                GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            totalRayQueries += refreshRayQueries;
            totalPolygonPoints += refreshPolygonPoints;
            maximumRayQueriesPerObserver = Math.Max(
                maximumRayQueriesPerObserver,
                _lastMaximumRayQueriesPerObserver);
        }

        int gen0Collections = GC.CollectionCount(0) - gen0Before;
        Array.Sort(refreshMilliseconds);

        double averageRayQueriesPerRefresh = (double)totalRayQueries / MeasuredRefreshes;
        return new MeasurementResult
        {
            MeasuredRefreshes = MeasuredRefreshes,
            AverageRefreshMilliseconds = Average(refreshMilliseconds),
            P50RefreshMilliseconds = Percentile(refreshMilliseconds, 0.50),
            P95RefreshMilliseconds = Percentile(refreshMilliseconds, 0.95),
            P99RefreshMilliseconds = Percentile(refreshMilliseconds, 0.99),
            AverageRayQueriesPerRefresh = averageRayQueriesPerRefresh,
            AverageRayQueriesPerObserver = (double)totalRayQueries
                / (MeasuredRefreshes * observers.Length),
            MaximumRayQueriesForOneObserver = maximumRayQueriesPerObserver,
            EstimatedRayQueriesPerSecondAtConfiguredInterval =
                averageRayQueriesPerRefresh / HostRefreshIntervalSeconds,
            AveragePolygonPointsPerObserver = (double)totalPolygonPoints
                / (MeasuredRefreshes * observers.Length),
            AverageManagedAllocatedBytesPerRefresh =
                (double)totalManagedAllocatedBytes / MeasuredRefreshes,
            ManagedGen0Collections = gen0Collections
        };
    }

    private int _lastMaximumRayQueriesPerObserver;

    private void RunRefresh(
        ObserverSample[] observers,
        PhysicsDirectSpaceState2D spaceState,
        VisibilityPolygonScratch? scratch,
        out int totalRayQueries,
        out int totalPolygonPoints)
    {
        IReadOnlyList<Vector2> vertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        totalRayQueries = 0;
        totalPolygonPoints = 0;
        _lastMaximumRayQueriesPerObserver = 0;

        foreach (ObserverSample observer in observers)
        {
            Vector2[] polygon;
            int rayQueries;
            if (scratch is null)
            {
                polygon = VisibilityPolygonCalculator.Calculate(
                    spaceState,
                    observer.Position,
                    observer.Facing,
                    _profile.VisionRadius,
                    _profile.FieldOfViewDegrees,
                    _profile.RayCount,
                    _profile.OccluderCollisionMask,
                    vertices,
                    null,
                    out rayQueries);
            }
            else
            {
                polygon = VisibilityPolygonCalculator.Calculate(
                    spaceState,
                    observer.Position,
                    observer.Facing,
                    _profile.VisionRadius,
                    _profile.FieldOfViewDegrees,
                    _profile.RayCount,
                    _profile.OccluderCollisionMask,
                    vertices,
                    null,
                    scratch,
                    out rayQueries);
            }

            if (polygon.Length < 3 || rayQueries < _profile.RayCount + 1)
            {
                throw new InvalidOperationException(
                    $"Vision calculation did not produce its expected base samples: points={polygon.Length}, rays={rayQueries}.");
            }

            totalRayQueries += rayQueries;
            totalPolygonPoints += polygon.Length;
            _lastMaximumRayQueriesPerObserver = Math.Max(
                _lastMaximumRayQueriesPerObserver,
                rayQueries);
        }
    }

    private ObserverSample[] CreateOneVsOneObservers()
    {
        Marker2D teamA = _arenaRoot.GetNode<Marker2D>("SpawnPoints/TeamA/Spawn3");
        Marker2D teamB = _arenaRoot.GetNode<Marker2D>("SpawnPoints/TeamB/Spawn3");

        return
        [
            new ObserverSample(teamA.GlobalPosition, Vector2.Right),
            new ObserverSample(teamB.GlobalPosition, Vector2.Left)
        ];
    }

    private ObserverSample[] CreateMaximumLoadObservers()
    {
        List<ObserverSample> playerObservers = new(12);
        for (int index = 1; index <= 6; index++)
        {
            Marker2D teamA = _arenaRoot.GetNode<Marker2D>($"SpawnPoints/TeamA/Spawn{index}");
            Marker2D teamB = _arenaRoot.GetNode<Marker2D>($"SpawnPoints/TeamB/Spawn{index}");
            playerObservers.Add(new ObserverSample(teamA.GlobalPosition, Vector2.Right));
            playerObservers.Add(new ObserverSample(teamB.GlobalPosition, Vector2.Left));
        }

        List<ObserverSample> allObservers = new(18);
        allObservers.AddRange(playerObservers);

        // Spectators observe living Players. Reuse six live target poses rather than inventing
        // six additional independent Player locations.
        int[] spectatorTargetIndices = [0, 1, 4, 5, 8, 9];
        foreach (int targetIndex in spectatorTargetIndices)
        {
            allObservers.Add(playerObservers[targetIndex]);
        }

        return allObservers.ToArray();
    }

    private static double Average(double[] sortedSamples)
    {
        double total = 0.0;
        foreach (double sample in sortedSamples)
        {
            total += sample;
        }

        return total / sortedSamples.Length;
    }

    private static double Percentile(double[] sortedSamples, double percentile)
    {
        int index = Math.Clamp(
            (int)Math.Ceiling(percentile * sortedSamples.Length) - 1,
            0,
            sortedSamples.Length - 1);
        return sortedSamples[index];
    }

    private void Fail(Exception exception)
    {
        GD.PushError($"VISION_PERFORMANCE_FAIL: {exception}");
        GetTree().Quit(1);
    }

    private sealed class ScenarioResult
    {
        public string Name { get; set; } = string.Empty;
        public int PlayerObservers { get; set; }
        public int SpectatorObservers { get; set; }
        public int TotalObservers { get; set; }
        public bool PolygonResultsEquivalent { get; set; }
        public MeasurementResult Baseline { get; set; } = new();
        public MeasurementResult ReusedScratch { get; set; } = new();
    }

    private sealed class MeasurementResult
    {
        public int MeasuredRefreshes { get; set; }
        public double AverageRefreshMilliseconds { get; set; }
        public double P50RefreshMilliseconds { get; set; }
        public double P95RefreshMilliseconds { get; set; }
        public double P99RefreshMilliseconds { get; set; }
        public double AverageRayQueriesPerRefresh { get; set; }
        public double AverageRayQueriesPerObserver { get; set; }
        public int MaximumRayQueriesForOneObserver { get; set; }
        public double EstimatedRayQueriesPerSecondAtConfiguredInterval { get; set; }
        public double AveragePolygonPointsPerObserver { get; set; }
        public double AverageManagedAllocatedBytesPerRefresh { get; set; }
        public int ManagedGen0Collections { get; set; }
    }

}
