using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Profiles the production Host visibility pipeline with representative and maximum Room rosters.
/// Remote PeerIds are synthetic: the benchmark measures coordinator CPU/allocation and synchronizer
/// state updates, not ENet serialization or network throughput.
/// </summary>
public partial class HostVisibilityPipelineProfileTest : Node
{
    private const int WarmupRefreshes = 10;
    private const int MeasuredRefreshes = 100;
    private const int BreakdownWarmupRefreshes = 5;
    private const int BreakdownMeasuredRefreshes = 30;
    private const string OutputEnvironmentVariable = "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT";
    private const string CommitEnvironmentVariable = "ONLINEGAME_PROFILE_COMMIT";

    private enum BenchmarkStage
    {
        None,
        RunOneVsOne,
        PrepareMaximum,
        RunMaximum
    }

    private delegate List<CharacterController> GetActiveCharactersHandler();

    private delegate void UpdateRemoteVisibilityHandler(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> connectedPeerIds,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices);

    private delegate void UpdateHostLocalVisibilityHandler(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices);

    private delegate VisionFrame? GetOrCalculateFrameHandler(
        Dictionary<CharacterController, VisionFrame?> framesByObserver,
        PhysicsDirectSpaceState2D spaceState,
        CharacterController observer,
        IReadOnlyList<Vector2> occluderVertices);

    private delegate CharacterController? ResolveObserverHandler(
        RoomParticipant recipient,
        IReadOnlyList<RoomParticipant> participants);

    private delegate VisionFrame? CalculateFrameHandler(
        PhysicsDirectSpaceState2D spaceState,
        CharacterController observer,
        IReadOnlyList<Vector2> occluderVertices);

    private delegate bool IsCharacterVisibleHandler(
        int recipientPeerId,
        int observerTeam,
        CharacterController character,
        VisionFrame? frame);

    private Main _main = null!;
    private RoomLobby _roomLobby = null!;
    private RoomMembership _membership = null!;
    private MatchCharacterManager _characterManager = null!;
    private HostPlayerVisibilityCoordinator _hostVisibility = null!;
    private NetworkConnection _networkConnection = null!;
    private Node2D _arenaRoot = null!;
    private Node2D _spawnedPlayers = null!;
    private VisionProfile _profile = null!;
    private VisionOccluderSource _occluderSource = null!;

    private GetActiveCharactersHandler _getActiveCharacters = null!;
    private UpdateRemoteVisibilityHandler _updateRemoteVisibility = null!;
    private UpdateHostLocalVisibilityHandler _updateHostLocalVisibility = null!;
    private ResolveObserverHandler _resolveObserver = null!;
    private CalculateFrameHandler _calculateFrame = null!;
    private GetOrCalculateFrameHandler _getOrCalculateFrame = null!;
    private IsCharacterVisibleHandler _isCharacterVisible = null!;

    private BenchmarkStage _stage;
    private bool _failed;
    private readonly List<ScenarioResult> _results = new();

    public override void _Ready()
    {
        SetPhysicsProcess(false);
        Callable.From(SetupAsync).CallDeferred();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_failed)
        {
            return;
        }

        try
        {
            switch (_stage)
            {
                case BenchmarkStage.RunOneVsOne:
                    _results.Add(MeasureScenario(
                        "1v1",
                        expectedPlayers: 2,
                        expectedSpectators: 0,
                        varyAim: false));
                    CleanupScenario();
                    _stage = BenchmarkStage.PrepareMaximum;
                    SetPhysicsProcess(false);
                    Callable.From(PrepareMaximumAsync).CallDeferred();
                    break;

                case BenchmarkStage.RunMaximum:
                    _results.Add(MeasureScenario(
                        "12 Players + 6 Spectators",
                        expectedPlayers: 12,
                        expectedSpectators: 6,
                        varyAim: true));
                    CompleteBenchmark();
                    break;
            }
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private async void SetupAsync()
    {
        try
        {
            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the production Main scene.");
            _main = mainScene.Instantiate<Main>();
            AddChild(_main);

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            _roomLobby = _main.GetNode<RoomLobby>("RoomLobby");
            _characterManager = _main.GetNode<MatchCharacterManager>("MatchCharacterManager");
            _hostVisibility = _main.GetNode<HostPlayerVisibilityCoordinator>("HostPlayerVisibility");
            _networkConnection = _main.GetNode<NetworkConnection>("NetworkConnection");
            _arenaRoot = _main.GetNode<Node2D>("TestArena");
            _spawnedPlayers = _main.GetNode<Node2D>("TestArena/SpawnedCharacters");

            Button hostButton = _main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            hostButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (!Multiplayer.HasMultiplayerPeer()
                || !Multiplayer.IsServer()
                || !_networkConnection.IsServer)
            {
                throw new InvalidOperationException(
                    "The production Main scene did not start an ENet Host for the visibility benchmark.");
            }

            if (Multiplayer.GetUniqueId() <= 0)
            {
                throw new InvalidOperationException("Godot returned an invalid Host PeerId.");
            }

            _membership = GetPrivateField<RoomMembership>(_roomLobby, "_membership");
            if (!_membership.TryAddPlayer(
                peerId: 2,
                slotsPerTeam: 1,
                out string addPlayerError))
            {
                throw new InvalidOperationException(
                    $"Could not create the opposing 1v1 Player: {addPlayerError}");
            }

            VisionMapSettings mapSettings = _arenaRoot.GetNode<VisionMapSettings>("VisionSettings");
            if (!mapSettings.TryGetProfile(out VisionProfile? profile, out string profileError)
                || profile is null)
            {
                throw new InvalidOperationException(
                    $"TestArena Vision profile is invalid: {profileError}");
            }

            _profile = profile;
            _occluderSource = GetPrivateField<VisionOccluderSource>(
                _hostVisibility,
                "_occluderSource");

            BindProductionMethods();
            await PrepareScenarioAsync(expectedPlayers: 2, expectedSpectators: 0);

            _stage = BenchmarkStage.RunOneVsOne;
            SetPhysicsProcess(true);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private async void PrepareMaximumAsync()
    {
        try
        {
            // ReleaseAll uses QueueFree for active Characters; let those nodes leave the tree first.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            _membership.Reset();
            int hostPeerId = Multiplayer.GetUniqueId();
            if (!_membership.TryAddHost(hostPeerId))
            {
                throw new InvalidOperationException("Could not restore the Host participant.");
            }

            // The Host occupies Team A slot 0. Eleven Players fill the remaining five Team A
            // slots and all six Team B slots under the configured capacity.
            for (int peerId = 2; peerId <= 12; peerId++)
            {
                if (!_membership.TryAddPlayer(
                    peerId,
                    slotsPerTeam: 6,
                    out string playerError))
                {
                    throw new InvalidOperationException(
                        $"Could not add maximum-load Player {peerId}: {playerError}");
                }
            }

            for (int peerId = 13; peerId <= 18; peerId++)
            {
                if (!_membership.TryAddSpectator(
                    peerId,
                    spectatorCapacity: 6,
                    out string spectatorError))
                {
                    throw new InvalidOperationException(
                        $"Could not add maximum-load Spectator {peerId}: {spectatorError}");
                }
            }

            await PrepareScenarioAsync(expectedPlayers: 12, expectedSpectators: 6);

            // Give the six Spectators distinct valid living Player targets, matching the
            // current observer-selection model and ensuring all six spectator frames are exercised.
            for (int spectatorPeerId = 13; spectatorPeerId <= 18; spectatorPeerId++)
            {
                _hostVisibility.SetSpectatorTarget(spectatorPeerId, spectatorPeerId - 11);
            }

            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            _stage = BenchmarkStage.RunMaximum;
            SetPhysicsProcess(true);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private async Task PrepareScenarioAsync(int expectedPlayers, int expectedSpectators)
    {
        List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
        int actualPlayers = participants.Count(item => item.Role == RoomRoles.Player);
        int actualSpectators = participants.Count(item => item.Role == RoomRoles.Spectator);
        if (actualPlayers != expectedPlayers || actualSpectators != expectedSpectators)
        {
            throw new InvalidOperationException(
                $"Expected {expectedPlayers} Players + {expectedSpectators} Spectators, got {actualPlayers} + {actualSpectators}.");
        }

        List<MatchPlayerSeed> seeds = participants
            .Where(item => item.Role == RoomRoles.Player)
            .Select(item => new MatchPlayerSeed(item.PeerId, item.Team, item.Slot))
            .ToList();
        MatchRoster candidateRoster = MatchRoster.CreateCandidate(seeds);

        if (!_characterManager.CreateCharactersForMatch(
            candidateRoster,
            participants,
            ResolveSpawnPosition))
        {
            throw new InvalidOperationException(
                $"MatchCharacterManager could not create {expectedPlayers} Player Characters.");
        }

        if (!_hostVisibility.Initialize(
            _characterManager,
            _roomLobby,
            _arenaRoot,
            _profile,
            static _ => false,
            out string initializeError))
        {
            throw new InvalidOperationException(
                $"HostPlayerVisibilityCoordinator could not initialize: {initializeError}");
        }

        _hostVisibility.SetMatchActive(true);

        // The benchmark explicitly invokes the exact production visibility stages with a
        // synthetic remote-peer set. Disable timer-driven passes to prevent overlapping work.
        _hostVisibility.SetPhysicsProcess(false);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (_characterManager.CharacterCount != expectedPlayers)
        {
            throw new InvalidOperationException(
                $"Expected {expectedPlayers} registered Characters, got {_characterManager.CharacterCount}.");
        }
    }

    private void BindProductionMethods()
    {
        _getActiveCharacters = CreateInstanceDelegate<GetActiveCharactersHandler>(
            _hostVisibility,
            "GetActiveCharacters");
        _updateRemoteVisibility = CreateInstanceDelegate<UpdateRemoteVisibilityHandler>(
            _hostVisibility,
            "UpdateRemoteVisibility");
        _updateHostLocalVisibility = CreateInstanceDelegate<UpdateHostLocalVisibilityHandler>(
            _hostVisibility,
            "UpdateHostLocalVisibility");
        _resolveObserver = CreateInstanceDelegate<ResolveObserverHandler>(
            _hostVisibility,
            "ResolveObserver");
        _calculateFrame = CreateInstanceDelegate<CalculateFrameHandler>(
            _hostVisibility,
            "CalculateFrame");
        _getOrCalculateFrame = CreateInstanceDelegate<GetOrCalculateFrameHandler>(
            _hostVisibility,
            "GetOrCalculateFrame");
        _isCharacterVisible = CreateStaticDelegate<IsCharacterVisibleHandler>(
            typeof(HostPlayerVisibilityCoordinator),
            "IsCharacterVisible");
    }

    private ScenarioResult MeasureScenario(
        string scenarioName,
        int expectedPlayers,
        int expectedSpectators,
        bool varyAim)
    {
        int hostPeerId = Multiplayer.GetUniqueId();
        List<RoomParticipant> initialParticipants = _roomLobby.GetParticipantSnapshot();
        int actualPlayers = initialParticipants.Count(item =>
            item.Role == RoomRoles.Player && item.IsConnected);
        int actualSpectators = initialParticipants.Count(item =>
            item.Role == RoomRoles.Spectator && item.IsConnected);

        if (actualPlayers != expectedPlayers || actualSpectators != expectedSpectators)
        {
            throw new InvalidOperationException(
                $"Scenario '{scenarioName}' has an unexpected Room snapshot: {actualPlayers} Players + {actualSpectators} Spectators.");
        }

        List<int> remotePeerIds = initialParticipants
            .Where(item => item.IsConnected && item.PeerId != hostPeerId)
            .Select(item => item.PeerId)
            .ToList();
        if (remotePeerIds.Count != expectedPlayers + expectedSpectators - 1)
        {
            throw new InvalidOperationException(
                $"Scenario '{scenarioName}' expected {expectedPlayers + expectedSpectators - 1} synthetic remote recipients, got {remotePeerIds.Count}.");
        }

        List<CharacterController> initialCharacters = _getActiveCharacters();
        if (initialCharacters.Count != expectedPlayers)
        {
            throw new InvalidOperationException(
                $"Scenario '{scenarioName}' expected {expectedPlayers} active Characters, got {initialCharacters.Count}.");
        }

        for (int warmup = 0; warmup < WarmupRefreshes; warmup++)
        {
            if (varyAim)
            {
                ApplyAimPattern(initialCharacters, warmup);
            }

            RunUnmeasuredRefresh(remotePeerIds);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        double[] totalRefreshMilliseconds = new double[MeasuredRefreshes];
        long[] totalRefreshAllocatedBytes = new long[MeasuredRefreshes];
        int[] visibilityStateChanges = new int[MeasuredRefreshes];

        StageSamples characterSnapshot = new(MeasuredRefreshes);
        StageSamples participantSnapshot = new(MeasuredRefreshes);
        StageSamples connectedPeerSet = new(MeasuredRefreshes);
        StageSamples occluderGeometry = new(MeasuredRefreshes);
        StageSamples physicsSpaceState = new(MeasuredRefreshes);
        StageSamples remoteVisibility = new(MeasuredRefreshes);
        StageSamples hostLocalVisibility = new(MeasuredRefreshes);

        int gen0Before = GC.CollectionCount(0);
        for (int refresh = 0; refresh < MeasuredRefreshes; refresh++)
        {
            if (varyAim)
            {
                ApplyAimPattern(initialCharacters, WarmupRefreshes + refresh);
            }

            bool[,] previousVisibility = CaptureVisibilityState(initialCharacters, remotePeerIds);
            long totalAllocationStart = GC.GetAllocatedBytesForCurrentThread();
            long totalTimerStart = Stopwatch.GetTimestamp();

            long allocationStart = GC.GetAllocatedBytesForCurrentThread();
            long timerStart = Stopwatch.GetTimestamp();
            List<CharacterController> characters = _getActiveCharacters();
            characterSnapshot.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
            participantSnapshot.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            HashSet<int> connectedPeerIds = new(remotePeerIds);
            connectedPeerSet.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            IReadOnlyList<Vector2> occluderVertices = _occluderSource.GetWorldVertices(
                _profile.OccluderCollisionMask);
            occluderGeometry.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            PhysicsDirectSpaceState2D spaceState = _arenaRoot.GetWorld2D().DirectSpaceState;
            physicsSpaceState.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            timerStart = Stopwatch.GetTimestamp();
            _updateRemoteVisibility(
                characters,
                participants,
                connectedPeerIds,
                spaceState,
                occluderVertices);
            remoteVisibility.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            allocationStart = GC.GetAllocatedBytesForCurrentThread();
            timerStart = Stopwatch.GetTimestamp();
            _updateHostLocalVisibility(
                characters,
                participants,
                spaceState,
                occluderVertices);
            hostLocalVisibility.Record(
                refresh,
                Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocationStart);

            totalRefreshMilliseconds[refresh] =
                Stopwatch.GetElapsedTime(totalTimerStart).TotalMilliseconds;
            totalRefreshAllocatedBytes[refresh] =
                GC.GetAllocatedBytesForCurrentThread() - totalAllocationStart;
            visibilityStateChanges[refresh] = CountVisibilityStateChanges(
                initialCharacters,
                remotePeerIds,
                previousVisibility);
        }

        int gen0Collections = GC.CollectionCount(0) - gen0Before;
        RecipientBreakdown recipientBreakdown = MeasureRecipientBreakdown(
            initialCharacters,
            initialParticipants,
            remotePeerIds,
            _occluderSource.GetWorldVertices(_profile.OccluderCollisionMask),
            _arenaRoot.GetWorld2D().DirectSpaceState,
            hostPeerId);

        return new ScenarioResult
        {
            Name = scenarioName,
            PlayerObservers = expectedPlayers,
            SpectatorObservers = expectedSpectators,
            CharacterCount = initialCharacters.Count,
            RemoteRecipientCount = remotePeerIds.Count,
            MeasuredRefreshes = MeasuredRefreshes,
            TotalRefresh = StageSummary.From(totalRefreshMilliseconds, totalRefreshAllocatedBytes),
            CharacterSnapshot = characterSnapshot.ToSummary(),
            ParticipantSnapshot = participantSnapshot.ToSummary(),
            ConnectedPeerSet = connectedPeerSet.ToSummary(),
            OccluderGeometry = occluderGeometry.ToSummary(),
            PhysicsSpaceState = physicsSpaceState.ToSummary(),
            RemoteVisibility = remoteVisibility.ToSummary(),
            HostLocalVisibility = hostLocalVisibility.ToSummary(),
            ManagedGen0Collections = gen0Collections,
            AverageVisibilityStateChangesPerRefresh = visibilityStateChanges.Average(),
            TotalVisibilityStateChanges = visibilityStateChanges.Sum(),
            RecipientBreakdown = recipientBreakdown
        };
    }

    private void RunUnmeasuredRefresh(IReadOnlyList<int> remotePeerIds)
    {
        List<CharacterController> characters = _getActiveCharacters();
        List<RoomParticipant> participants = _roomLobby.GetParticipantSnapshot();
        HashSet<int> connectedPeerIds = new(remotePeerIds);
        IReadOnlyList<Vector2> vertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);
        PhysicsDirectSpaceState2D spaceState = _arenaRoot.GetWorld2D().DirectSpaceState;
        _updateRemoteVisibility(
            characters, participants, connectedPeerIds, spaceState, vertices);
        _updateHostLocalVisibility(
            characters, participants, spaceState, vertices);
    }

    private RecipientBreakdown MeasureRecipientBreakdown(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> participants,
        IReadOnlyList<int> remotePeerIds,
        IReadOnlyList<Vector2> occluderVertices,
        PhysicsDirectSpaceState2D spaceState,
        int hostPeerId)
    {
        HashSet<int> remotePeers = new(remotePeerIds);
        RoomParticipant[] recipients = participants
            .Where(item => item.IsConnected
                && (item.PeerId == hostPeerId || remotePeers.Contains(item.PeerId)))
            .ToArray();

        double[] observerResolution = new double[BreakdownMeasuredRefreshes];
        double[] polygonCalculation = new double[BreakdownMeasuredRefreshes];
        double[] characterVisibility = new double[BreakdownMeasuredRefreshes];
        double[] replicationVisibility = new double[BreakdownMeasuredRefreshes];
        double[] localPresentation = new double[BreakdownMeasuredRefreshes];

        long totalFrames = 0;
        long totalCharacterChecks = 0;
        long totalCircleIntersections = 0;
        long totalReplicationCalls = 0;
        long totalLocalCalls = 0;
        long totalPolygonPoints = 0;

        for (int warmup = 0; warmup < BreakdownWarmupRefreshes; warmup++)
        {
            ReplayRecipientStages(
                characters, recipients, participants, remotePeers, hostPeerId,
                spaceState, occluderVertices,
                out _, out _, out _, out _, out _, out _, out _, out _, out _);
        }

        for (int refresh = 0; refresh < BreakdownMeasuredRefreshes; refresh++)
        {
            ReplayRecipientStages(
                characters, recipients, participants, remotePeers, hostPeerId,
                spaceState, occluderVertices,
                out double resolveMs,
                out double calculateMs,
                out double visibilityMs,
                out double replicationMs,
                out double localMs,
                out long characterChecks,
                out long intersections,
                out long frames,
                out long polygonPoints);

            observerResolution[refresh] = resolveMs;
            polygonCalculation[refresh] = calculateMs;
            characterVisibility[refresh] = visibilityMs;
            replicationVisibility[refresh] = replicationMs;
            localPresentation[refresh] = localMs;

            totalCharacterChecks += characterChecks;
            totalCircleIntersections += intersections;
            totalFrames += frames;
            totalPolygonPoints += polygonPoints;
            totalReplicationCalls += (long)remotePeers.Count * characters.Count;
            totalLocalCalls += characters.Count;
        }

        FrameCacheExperiment frameCacheExperiment = MeasureFrameCacheExperiment(
            characters,
            recipients,
            participants,
            remotePeers,
            hostPeerId,
            spaceState,
            occluderVertices);

        return new RecipientBreakdown
        {
            DiagnosticRefreshes = BreakdownMeasuredRefreshes,
            RecipientCount = recipients.Length,
            ObserverResolutionsPerRefresh = recipients.Length,
            FramesCalculatedPerRefresh = (double)totalFrames / BreakdownMeasuredRefreshes,
            CharacterVisibilityChecksPerRefresh = (double)totalCharacterChecks / BreakdownMeasuredRefreshes,
            PolygonCircleIntersectionChecksPerRefresh = (double)totalCircleIntersections / BreakdownMeasuredRefreshes,
            ReplicationVisibilityCallsPerRefresh = (double)totalReplicationCalls / BreakdownMeasuredRefreshes,
            LocalPresentationCallsPerRefresh = (double)totalLocalCalls / BreakdownMeasuredRefreshes,
            PolygonPointsPerRefresh = (double)totalPolygonPoints / BreakdownMeasuredRefreshes,
            ObserverResolution = StageSummary.From(observerResolution),
            PolygonCalculation = StageSummary.From(polygonCalculation),
            CharacterVisibilityAndIntersection = StageSummary.From(characterVisibility),
            ReplicationVisibility = StageSummary.From(replicationVisibility),
            HostLocalPresentation = StageSummary.From(localPresentation),
            FrameCacheExperiment = frameCacheExperiment
        };
    }

    private FrameCacheExperiment MeasureFrameCacheExperiment(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> recipients,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> remotePeers,
        int hostPeerId,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices)
    {
        double[] baselineMilliseconds = new double[BreakdownMeasuredRefreshes];
        long[] baselineAllocatedBytes = new long[BreakdownMeasuredRefreshes];
        double[] cachedMilliseconds = new double[BreakdownMeasuredRefreshes];
        long[] cachedAllocatedBytes = new long[BreakdownMeasuredRefreshes];

        long baselineFrameCalculations = 0;
        long cachedFrameCalculations = 0;
        long cacheHits = 0;
        long cachedObserverEntries = 0;
        int frameSnapshotsCompared = 0;

        // Warm both paths and verify recipient visibility plus exact VisionFrame geometry
        // before taking timing samples.
        for (int warmup = 0; warmup < BreakdownWarmupRefreshes; warmup++)
        {
            ReplayResult baseline = ReplayVisibilityPass(
                characters, recipients, participants, remotePeers, hostPeerId,
                spaceState, occluderVertices, useFrameCache: false);
            ReplayResult cached = ReplayVisibilityPass(
                characters, recipients, participants, remotePeers, hostPeerId,
                spaceState, occluderVertices, useFrameCache: true);
            frameSnapshotsCompared += AssertReplayResultsEquivalent(
                baseline,
                cached,
                warmup);
        }

        for (int refresh = 0; refresh < BreakdownMeasuredRefreshes; refresh++)
        {
            ReplayMeasurement baseline;
            ReplayMeasurement cached;

            // Alternate execution order to reduce systematic first/second-run bias.
            if ((refresh & 1) == 0)
            {
                baseline = MeasureVisibilityPass(
                    characters, recipients, participants, remotePeers, hostPeerId,
                    spaceState, occluderVertices, useFrameCache: false);
                cached = MeasureVisibilityPass(
                    characters, recipients, participants, remotePeers, hostPeerId,
                    spaceState, occluderVertices, useFrameCache: true);
            }
            else
            {
                cached = MeasureVisibilityPass(
                    characters, recipients, participants, remotePeers, hostPeerId,
                    spaceState, occluderVertices, useFrameCache: true);
                baseline = MeasureVisibilityPass(
                    characters, recipients, participants, remotePeers, hostPeerId,
                    spaceState, occluderVertices, useFrameCache: false);
            }

            frameSnapshotsCompared += AssertReplayResultsEquivalent(
                baseline.Result,
                cached.Result,
                BreakdownWarmupRefreshes + refresh);

            baselineMilliseconds[refresh] = baseline.ElapsedMilliseconds;
            baselineAllocatedBytes[refresh] = baseline.AllocatedBytes;
            cachedMilliseconds[refresh] = cached.ElapsedMilliseconds;
            cachedAllocatedBytes[refresh] = cached.AllocatedBytes;

            baselineFrameCalculations += baseline.Result.FrameCalculationCalls;
            cachedFrameCalculations += cached.Result.FrameCalculationCalls;
            cacheHits += cached.Result.FrameCacheHits;
            cachedObserverEntries += cached.Result.CachedObserverEntries;
        }

        double baselineFramesPerRefresh =
            (double)baselineFrameCalculations / BreakdownMeasuredRefreshes;
        double cachedFramesPerRefresh =
            (double)cachedFrameCalculations / BreakdownMeasuredRefreshes;

        return new FrameCacheExperiment
        {
            MeasuredRefreshes = BreakdownMeasuredRefreshes,
            VisibilityMatricesCompared = BreakdownWarmupRefreshes + BreakdownMeasuredRefreshes,
            VisibilityResultsEquivalent = true,
            FrameSnapshotsCompared = frameSnapshotsCompared,
            FrameGeometryResultsEquivalent = true,
            BaselineFrameCalculationCallsPerRefresh = baselineFramesPerRefresh,
            CachedFrameCalculationCallsPerRefresh = cachedFramesPerRefresh,
            CachedObserverEntriesPerRefresh =
                (double)cachedObserverEntries / BreakdownMeasuredRefreshes,
            CacheHitsPerRefresh = (double)cacheHits / BreakdownMeasuredRefreshes,
            FrameCalculationReductionPercent = baselineFramesPerRefresh <= 0.0
                ? 0.0
                : (1.0 - cachedFramesPerRefresh / baselineFramesPerRefresh) * 100.0,
            BaselineReplay = StageSummary.From(baselineMilliseconds, baselineAllocatedBytes),
            PerRefreshFrameCacheReplay = StageSummary.From(cachedMilliseconds, cachedAllocatedBytes)
        };
    }

    private ReplayMeasurement MeasureVisibilityPass(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> recipients,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> remotePeers,
        int hostPeerId,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        bool useFrameCache)
    {
        long allocationStart = GC.GetAllocatedBytesForCurrentThread();
        long timerStart = Stopwatch.GetTimestamp();

        ReplayResult result = ReplayVisibilityPass(
            characters,
            recipients,
            participants,
            remotePeers,
            hostPeerId,
            spaceState,
            occluderVertices,
            useFrameCache);

        double elapsedMilliseconds = Stopwatch.GetElapsedTime(timerStart).TotalMilliseconds;
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;

        return new ReplayMeasurement
        {
            Result = result,
            ElapsedMilliseconds = elapsedMilliseconds,
            AllocatedBytes = allocatedBytes
        };
    }

    private ReplayResult ReplayVisibilityPass(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> recipients,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> remotePeers,
        int hostPeerId,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        bool useFrameCache)
    {
        Dictionary<CharacterController, VisionFrame?>? framesByObserver = useFrameCache
            ? new Dictionary<CharacterController, VisionFrame?>(ReferenceEqualityComparer.Instance)
            : null;
        bool[,] visibilityMatrix = new bool[recipients.Count, characters.Count];
        VisionFrame?[] framesByRecipient = new VisionFrame?[recipients.Count];

        long frameCalculationCalls = 0;
        long frameCacheHits = 0;

        for (int recipientIndex = 0; recipientIndex < recipients.Count; recipientIndex++)
        {
            RoomParticipant recipient = recipients[recipientIndex];
            CharacterController? observer = _resolveObserver(recipient, participants);
            int observerTeam = observer?.TeamId
                ?? (recipient.Role == RoomRoles.Player ? recipient.Team : -1);

            VisionFrame? frame = null;
            if (observer is not null)
            {
                if (framesByObserver is null)
                {
                    frame = _calculateFrame(spaceState, observer, occluderVertices);
                    frameCalculationCalls++;
                }
                else
                {
                    int cachedObserverCount = framesByObserver.Count;
                    frame = _getOrCalculateFrame(
                        framesByObserver,
                        spaceState,
                        observer,
                        occluderVertices);
                    if (framesByObserver.Count == cachedObserverCount)
                    {
                        frameCacheHits++;
                    }
                    else
                    {
                        frameCalculationCalls++;
                    }
                }
            }

            framesByRecipient[recipientIndex] = frame;

            for (int characterIndex = 0; characterIndex < characters.Count; characterIndex++)
            {
                CharacterController character = characters[characterIndex];
                bool visible = _isCharacterVisible(
                    recipient.PeerId,
                    observerTeam,
                    character,
                    frame);
                visibilityMatrix[recipientIndex, characterIndex] = visible;

                if (recipient.PeerId == hostPeerId)
                {
                    character.SetLocalPresentationVisible(visible);
                }
                else if (remotePeers.Contains(recipient.PeerId))
                {
                    character.SetReplicationVisibility(recipient.PeerId, visible);
                }
            }
        }

        return new ReplayResult
        {
            VisibilityMatrix = visibilityMatrix,
            FramesByRecipient = framesByRecipient,
            FrameCalculationCalls = frameCalculationCalls,
            FrameCacheHits = frameCacheHits,
            CachedObserverEntries = framesByObserver?.Count ?? 0
        };
    }

    private static int AssertReplayResultsEquivalent(
        ReplayResult expected,
        ReplayResult actual,
        int refreshIndex)
    {
        bool[,] expectedVisibility = expected.VisibilityMatrix;
        bool[,] actualVisibility = actual.VisibilityMatrix;
        if (expectedVisibility.GetLength(0) != actualVisibility.GetLength(0)
            || expectedVisibility.GetLength(1) != actualVisibility.GetLength(1))
        {
            throw new InvalidOperationException(
                "Frame-cache A/B replay changed the visibility matrix dimensions.");
        }

        if (expected.FramesByRecipient.Length != actual.FramesByRecipient.Length
            || expected.FramesByRecipient.Length != expectedVisibility.GetLength(0))
        {
            throw new InvalidOperationException(
                "Frame-cache A/B replay changed the recipient frame snapshot count.");
        }

        for (int recipientIndex = 0; recipientIndex < expectedVisibility.GetLength(0); recipientIndex++)
        {
            for (int characterIndex = 0; characterIndex < expectedVisibility.GetLength(1); characterIndex++)
            {
                if (expectedVisibility[recipientIndex, characterIndex]
                    != actualVisibility[recipientIndex, characterIndex])
                {
                    throw new InvalidOperationException(
                        $"Frame-cache A/B replay changed visibility at refresh {refreshIndex}, " +
                        $"recipient index {recipientIndex}, Character index {characterIndex}: " +
                        $"baseline={expectedVisibility[recipientIndex, characterIndex]}, " +
                        $"cached={actualVisibility[recipientIndex, characterIndex]}.");
                }
            }
        }

        int frameSnapshotsCompared = 0;
        for (int recipientIndex = 0; recipientIndex < expected.FramesByRecipient.Length; recipientIndex++)
        {
            VisionFrame? expectedFrame = expected.FramesByRecipient[recipientIndex];
            VisionFrame? actualFrame = actual.FramesByRecipient[recipientIndex];
            if ((expectedFrame is null) != (actualFrame is null))
            {
                throw new InvalidOperationException(
                    $"Frame-cache A/B replay changed null-frame output at refresh {refreshIndex}, " +
                    $"recipient index {recipientIndex}.");
            }

            if (expectedFrame is null || actualFrame is null)
            {
                continue;
            }

            if (!expectedFrame.Origin.X.Equals(actualFrame.Origin.X)
                || !expectedFrame.Origin.Y.Equals(actualFrame.Origin.Y)
                || !expectedFrame.FacingDirection.X.Equals(actualFrame.FacingDirection.X)
                || !expectedFrame.FacingDirection.Y.Equals(actualFrame.FacingDirection.Y))
            {
                throw new InvalidOperationException(
                    $"Frame-cache A/B replay changed VisionFrame origin/facing at refresh {refreshIndex}, " +
                    $"recipient index {recipientIndex}.");
            }

            ReadOnlySpan<Vector2> expectedPolygon = expectedFrame.WorldPolygon.Span;
            ReadOnlySpan<Vector2> actualPolygon = actualFrame.WorldPolygon.Span;
            if (expectedPolygon.Length != actualPolygon.Length)
            {
                throw new InvalidOperationException(
                    $"Frame-cache A/B replay changed polygon point count at refresh {refreshIndex}, " +
                    $"recipient index {recipientIndex}: baseline={expectedPolygon.Length}, " +
                    $"cached={actualPolygon.Length}.");
            }

            for (int pointIndex = 0; pointIndex < expectedPolygon.Length; pointIndex++)
            {
                if (!expectedPolygon[pointIndex].X.Equals(actualPolygon[pointIndex].X)
                    || !expectedPolygon[pointIndex].Y.Equals(actualPolygon[pointIndex].Y))
                {
                    throw new InvalidOperationException(
                        $"Frame-cache A/B replay changed polygon point at refresh {refreshIndex}, " +
                        $"recipient index {recipientIndex}, point index {pointIndex}.");
                }
            }

            frameSnapshotsCompared++;
        }

        return frameSnapshotsCompared;
    }

    private void ReplayRecipientStages(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<RoomParticipant> recipients,
        IReadOnlyList<RoomParticipant> participants,
        HashSet<int> remotePeers,
        int hostPeerId,
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> occluderVertices,
        out double resolveMilliseconds,
        out double calculateMilliseconds,
        out double visibilityMilliseconds,
        out double replicationMilliseconds,
        out double localMilliseconds,
        out long characterChecks,
        out long intersections,
        out long framesCalculated,
        out long polygonPoints)
    {
        resolveMilliseconds = 0.0;
        calculateMilliseconds = 0.0;
        visibilityMilliseconds = 0.0;
        replicationMilliseconds = 0.0;
        localMilliseconds = 0.0;
        characterChecks = 0;
        intersections = 0;
        framesCalculated = 0;
        polygonPoints = 0;

        foreach (RoomParticipant recipient in recipients)
        {
            long startedAt = Stopwatch.GetTimestamp();
            CharacterController? observer = _resolveObserver(recipient, participants);
            resolveMilliseconds += Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

            int observerTeam = observer?.TeamId
                ?? (recipient.Role == RoomRoles.Player ? recipient.Team : -1);
            VisionFrame? frame = null;
            if (observer is not null)
            {
                startedAt = Stopwatch.GetTimestamp();
                frame = _calculateFrame(spaceState, observer, occluderVertices);
                calculateMilliseconds += Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                if (frame is not null)
                {
                    framesCalculated++;
                    polygonPoints += frame.WorldPolygon.Length;
                }
            }

            foreach (CharacterController character in characters)
            {
                characterChecks++;
                if (frame is not null
                    && character.ControlBinding.OwnerPeerId != recipient.PeerId
                    && (observerTeam == -1 || character.TeamId != observerTeam))
                {
                    intersections++;
                }

                startedAt = Stopwatch.GetTimestamp();
                bool visible = _isCharacterVisible(recipient.PeerId, observerTeam, character, frame);
                visibilityMilliseconds += Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

                startedAt = Stopwatch.GetTimestamp();
                if (recipient.PeerId == hostPeerId)
                {
                    character.SetLocalPresentationVisible(visible);
                    localMilliseconds += Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                }
                else if (remotePeers.Contains(recipient.PeerId))
                {
                    character.SetReplicationVisibility(recipient.PeerId, visible);
                    replicationMilliseconds += Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                }
            }
        }
    }

    private static bool[,] CaptureVisibilityState(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<int> remotePeerIds)
    {
        bool[,] state = new bool[characters.Count, remotePeerIds.Count];
        for (int characterIndex = 0; characterIndex < characters.Count; characterIndex++)
        {
            MultiplayerSynchronizer synchronizer =
                characters[characterIndex].GetNode<MultiplayerSynchronizer>("MultiplayerSynchronizer");
            for (int peerIndex = 0; peerIndex < remotePeerIds.Count; peerIndex++)
            {
                state[characterIndex, peerIndex] =
                    synchronizer.GetVisibilityFor(remotePeerIds[peerIndex]);
            }
        }

        return state;
    }

    private static int CountVisibilityStateChanges(
        IReadOnlyList<CharacterController> characters,
        IReadOnlyList<int> remotePeerIds,
        bool[,] previousState)
    {
        int changed = 0;
        for (int characterIndex = 0; characterIndex < characters.Count; characterIndex++)
        {
            MultiplayerSynchronizer synchronizer =
                characters[characterIndex].GetNode<MultiplayerSynchronizer>("MultiplayerSynchronizer");
            for (int peerIndex = 0; peerIndex < remotePeerIds.Count; peerIndex++)
            {
                if (synchronizer.GetVisibilityFor(remotePeerIds[peerIndex])
                    != previousState[characterIndex, peerIndex])
                {
                    changed++;
                }
            }
        }

        return changed;
    }

    private static void ApplyAimPattern(
        IReadOnlyList<CharacterController> characters,
        int refreshIndex)
    {
        for (int index = 0; index < characters.Count; index++)
        {
            characters[index].Rotation = ((refreshIndex + index) & 1) == 0
                ? 0.0f
                : Mathf.Pi;
        }
    }

    private Vector2 ResolveSpawnPosition(int teamId, int slot)
    {
        string teamName = teamId == 0 ? "TeamA" : "TeamB";
        Marker2D marker = _arenaRoot.GetNode<Marker2D>(
            $"SpawnPoints/{teamName}/Spawn{slot + 1}");
        return _spawnedPlayers.ToLocal(marker.GlobalPosition);
    }

    private void CleanupScenario()
    {
        _hostVisibility.Clear();
        _characterManager.ReleaseAllCharacters();
        if (_characterManager.CharacterCount != 0)
        {
            throw new InvalidOperationException(
                "MatchCharacterManager retained Characters after benchmark cleanup.");
        }
    }

    private void CompleteBenchmark()
    {
        object report = new
        {
            SchemaVersion = 3,
            Commit = OS.GetEnvironment(CommitEnvironmentVariable),
            Platform = OS.GetName(),
            ProcessorCount = OS.GetProcessorCount(),
            HostRefreshIntervalSeconds = 0.1,
            WarmupRefreshes,
            MeasuredRefreshes,
            BreakdownWarmupRefreshes,
            BreakdownMeasuredRefreshes,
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
                OccluderCornerCount = _occluderSource.GetWorldVertices(
                    _profile.OccluderCollisionMask).Count
            },
            Scenarios = _results,
            MeasurementNotes = new[]
            {
                "Uses the production Main scene and local ENet Host, actual RoomMembership snapshots, MatchCharacterManager, Player scenes, HostPlayerVisibilityCoordinator private stages, TestArena and VisionProfile.",
                "The 1v1 scenario has one synthetic remote Player recipient plus the real local Host view. The maximum scenario has 17 synthetic remote recipient PeerIds plus the real local Host view (12 Players + 6 Spectators total). Synthetic recipients are not connected ENet clients.",
                "The full pass measures active Character filtering, RoomParticipant snapshot creation, synthetic connected-peer HashSet creation, occluder vertex projection, DirectSpaceState acquisition, the exact production UpdateRemoteVisibility method and exact production UpdateHostLocalVisibility method.",
                "Reflection is used by this test harness only to invoke the current private production stages and helpers. Production Host visibility evaluates target-specific sectors and does not construct a full VisionFrame per observer; owner/team visibility policy and network behavior remain unchanged.",
                "RecipientBreakdown deliberately replays the original full-polygon ResolveObserver, CalculateFrame, IsCharacterVisible and setter methods as a reference baseline. Those timings are diagnostic and are not additive to TotalRefresh.",
                "FrameCacheExperiment is retained as a legacy reference-path experiment only. It compares direct per-recipient frame calculation with GetOrCalculateFrame and does not measure or represent the optimized production path.",
                "A/B replay time includes legacy observer resolution, full-polygon frame calculation, visibility checks, presentation/replication setters, matrix/frame capture and candidate dictionary allocation. It is diagnostic and is not additive to TotalRefresh.",
                "The full coordinator profile invokes the actual production remote and Host-local stages with target-sector visibility queries; no per-observer polygon cache is created.",
                "The maximum scenario alternates Player aim directions between measured refreshes to exercise visibility-state changes; the 1v1 scenario keeps aim fixed.",
                "Managed allocation and Gen0 counts cover the measured coordinator pass on the Host thread. Native Godot allocations are not included.",
                "SetReplicationVisibility is exercised using synthetic peer IDs against MultiplayerSynchronizer state. No remote clients are connected, so ENet serialization, network bytes/packets and network throughput are not measured.",
                "The benchmark excludes other Main systems, Bomb, combat, rendering, operating-system scheduling outside the measured calls and total Host physics-frame time. It is not a player-device FPS benchmark."
            }
        };

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        GD.Print($"HOST_VISIBILITY_PIPELINE_PROFILE: {json}");

        string outputPath = OS.GetEnvironment(OutputEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            string fullPath = Path.GetFullPath(outputPath);
            string? outputDirectory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            File.WriteAllText(fullPath, json);
            GD.Print($"HOST_VISIBILITY_PIPELINE_ARTIFACT: {fullPath}");
        }

        CleanupScenario();
        _networkConnection.Disconnect();
        _main.QueueFree();
        GD.Print("HOST_VISIBILITY_PIPELINE_PASS");
        GetTree().Quit();
    }

    private void Fail(Exception exception)
    {
        _failed = true;
        SetPhysicsProcess(false);
        GD.PushError($"HOST_VISIBILITY_PIPELINE_FAIL: {exception}");

        if (_hostVisibility is not null && GodotObject.IsInstanceValid(_hostVisibility))
        {
            _hostVisibility.Clear();
        }

        if (_characterManager is not null && GodotObject.IsInstanceValid(_characterManager))
        {
            _characterManager.ReleaseAllCharacters();
        }

        if (_networkConnection is not null && GodotObject.IsInstanceValid(_networkConnection))
        {
            _networkConnection.Disconnect();
        }

        if (_main is not null && GodotObject.IsInstanceValid(_main))
        {
            _main.QueueFree();
        }

        GetTree().Quit(1);
    }

    private static T GetPrivateField<T>(object instance, string fieldName)
    {
        FieldInfo field = instance.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(instance.GetType().Name, fieldName);
        return (T)(field.GetValue(instance)
            ?? throw new InvalidOperationException($"Private field {fieldName} is null."));
    }

    private static T CreateInstanceDelegate<T>(object target, string methodName)
        where T : Delegate
    {
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(target.GetType().Name, methodName);
        return (T)method.CreateDelegate(typeof(T), target);
    }

    private static T CreateStaticDelegate<T>(Type declaringType, string methodName)
        where T : Delegate
    {
        MethodInfo method = declaringType.GetMethod(
            methodName,
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(declaringType.Name, methodName);
        return (T)method.CreateDelegate(typeof(T));
    }

    private sealed class StageSamples
    {
        private readonly double[] _timeSamples;
        private readonly long[] _allocationSamples;

        public StageSamples(int sampleCount)
        {
            _timeSamples = new double[sampleCount];
            _allocationSamples = new long[sampleCount];
        }

        public void Record(int index, double milliseconds, long allocatedBytes)
        {
            _timeSamples[index] = milliseconds;
            _allocationSamples[index] = allocatedBytes;
        }

        public StageSummary ToSummary()
        {
            return StageSummary.From(_timeSamples, _allocationSamples);
        }
    }

    private sealed class StageSummary
    {
        public double MeanMilliseconds { get; set; }
        public double P50Milliseconds { get; set; }
        public double P95Milliseconds { get; set; }
        public double P99Milliseconds { get; set; }
        public double AverageManagedAllocatedBytes { get; set; }

        public static StageSummary From(double[] samples, long[]? allocations = null)
        {
            double[] sorted = (double[])samples.Clone();
            Array.Sort(sorted);
            return new StageSummary
            {
                MeanMilliseconds = sorted.Average(),
                P50Milliseconds = Percentile(sorted, 0.50),
                P95Milliseconds = Percentile(sorted, 0.95),
                P99Milliseconds = Percentile(sorted, 0.99),
                AverageManagedAllocatedBytes = allocations?.Average() ?? 0.0
            };
        }

        private static double Percentile(double[] sorted, double percentile)
        {
            int index = Math.Clamp(
                (int)Math.Ceiling(percentile * sorted.Length) - 1,
                0,
                sorted.Length - 1);
            return sorted[index];
        }
    }

    private sealed class ScenarioResult
    {
        public string Name { get; set; } = string.Empty;
        public int PlayerObservers { get; set; }
        public int SpectatorObservers { get; set; }
        public int CharacterCount { get; set; }
        public int RemoteRecipientCount { get; set; }
        public int MeasuredRefreshes { get; set; }
        public StageSummary TotalRefresh { get; set; } = new();
        public StageSummary CharacterSnapshot { get; set; } = new();
        public StageSummary ParticipantSnapshot { get; set; } = new();
        public StageSummary ConnectedPeerSet { get; set; } = new();
        public StageSummary OccluderGeometry { get; set; } = new();
        public StageSummary PhysicsSpaceState { get; set; } = new();
        public StageSummary RemoteVisibility { get; set; } = new();
        public StageSummary HostLocalVisibility { get; set; } = new();
        public int ManagedGen0Collections { get; set; }
        public double AverageVisibilityStateChangesPerRefresh { get; set; }
        public int TotalVisibilityStateChanges { get; set; }
        public RecipientBreakdown RecipientBreakdown { get; set; } = new();
    }

    private sealed class RecipientBreakdown
    {
        public int DiagnosticRefreshes { get; set; }
        public int RecipientCount { get; set; }
        public double ObserverResolutionsPerRefresh { get; set; }
        public double FramesCalculatedPerRefresh { get; set; }
        public double CharacterVisibilityChecksPerRefresh { get; set; }
        public double PolygonCircleIntersectionChecksPerRefresh { get; set; }
        public double ReplicationVisibilityCallsPerRefresh { get; set; }
        public double LocalPresentationCallsPerRefresh { get; set; }
        public double PolygonPointsPerRefresh { get; set; }
        public StageSummary ObserverResolution { get; set; } = new();
        public StageSummary PolygonCalculation { get; set; } = new();
        public StageSummary CharacterVisibilityAndIntersection { get; set; } = new();
        public StageSummary ReplicationVisibility { get; set; } = new();
        public StageSummary HostLocalPresentation { get; set; } = new();
        public FrameCacheExperiment FrameCacheExperiment { get; set; } = new();
    }

    private sealed class FrameCacheExperiment
    {
        public int MeasuredRefreshes { get; set; }
        public int VisibilityMatricesCompared { get; set; }
        public bool VisibilityResultsEquivalent { get; set; }
        public int FrameSnapshotsCompared { get; set; }
        public bool FrameGeometryResultsEquivalent { get; set; }
        public double BaselineFrameCalculationCallsPerRefresh { get; set; }
        public double CachedFrameCalculationCallsPerRefresh { get; set; }
        public double CachedObserverEntriesPerRefresh { get; set; }
        public double CacheHitsPerRefresh { get; set; }
        public double FrameCalculationReductionPercent { get; set; }
        public StageSummary BaselineReplay { get; set; } = new();
        public StageSummary PerRefreshFrameCacheReplay { get; set; } = new();
    }

    private sealed class ReplayMeasurement
    {
        public ReplayResult Result { get; set; } = new();
        public double ElapsedMilliseconds { get; set; }
        public long AllocatedBytes { get; set; }
    }

    private sealed class ReplayResult
    {
        public bool[,] VisibilityMatrix { get; set; } = new bool[0, 0];
        public VisionFrame?[] FramesByRecipient { get; set; } = Array.Empty<VisionFrame?>();
        public long FrameCalculationCalls { get; set; }
        public long FrameCacheHits { get; set; }
        public int CachedObserverEntries { get; set; }
    }
}
