using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OnlineGame.ArchitectureAnalyzers;

namespace OnlineGame.ArchitectureAnalyzers.Tests;

[TestClass]
public sealed class ArchitectureFitnessAnalyzerTests
{
    [TestMethod]
    public void AF01_Reports_Character_Domain_Reference_To_WorldItem()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "using World = WorldItemWorld; public class CharacterInventory { private World _world = null!; }"),
            new SourceFile(
                "scripts/world-item/WorldItemWorld.cs",
                "public class WorldItemWorld { }"));

        AssertHasDiagnostic(diagnostics, "OGAF001");
    }

    [TestMethod]
    public void AF01_Allows_Character_Reference_To_Item_Domain()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { private InventoryItemDefinition _definition = null!; }"),
            new SourceFile(
                "scripts/items/InventoryItemDefinition.cs",
                "public class InventoryItemDefinition { }"));

        AssertNoDiagnostic(diagnostics, "OGAF001");
    }

    [TestMethod]
    public void AF02_Reports_WorldItem_Reference_To_CharacterInventory()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/world-item/WorldItemWorld.cs",
                "using Inventory = CharacterInventory; public class WorldItemWorld { public Inventory? Current { get; set; } }"),
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { }"));

        AssertHasDiagnostic(diagnostics, "OGAF002");
    }

    [TestMethod]
    public void AF02_Allows_WorldItem_Reference_To_Item_Definition()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/world-item/WorldItemWorld.cs",
                "public class WorldItemWorld { private ItemDefinition _definition = null!; }"),
            new SourceFile(
                "scripts/items/ItemDefinition.cs",
                "public class ItemDefinition { }"));

        AssertNoDiagnostic(diagnostics, "OGAF002");
    }

    [DataTestMethod]
    [DataRow("RemoveItem")]
    [DataRow("TryAddInstance")]
    [DataRow("TryAddQuantity")]
    [DataRow("TryRemoveQuantity")]
    public void AF05_Reports_Each_CharacterInventory_Mutation_Call(string methodName)
    {
        string inventorySource = $@"
public class CharacterInventory
{{
    public void {methodName}() {{ }}
}}";
        string shopSource = $@"
public class ShopNetwork
{{
    public void Purchase(CharacterInventory inventory)
    {{
        inventory.{methodName}();
    }}
}}";

        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile("scripts/character/CharacterInventory.cs", inventorySource),
            new SourceFile("scripts/shop/ShopNetwork.cs", shopSource));

        AssertHasDiagnostic(diagnostics, "OGAF005");
    }

    [TestMethod]
    public void AF05_Detects_TryAddQuantity_FalseNegative_Regression()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { public void TryAddQuantity() { } }"),
            new SourceFile(
                "scripts/shop/ShopPurchaseCoordinator.cs",
                "public class ShopPurchaseCoordinator { public void Buy(CharacterInventory inventory) { inventory.TryAddQuantity(); } }"));

        AssertHasDiagnostic(diagnostics, "OGAF005");
    }

    [TestMethod]
    public void AF05_Resolves_CharacterInventory_Alias_At_CallSite()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { public void TryRemoveQuantity() { } }"),
            new SourceFile(
                "scripts/shop/ShopNetwork.cs",
                "using Inventory = CharacterInventory; public class ShopNetwork { public void Buy(Inventory inventory) { inventory.TryRemoveQuantity(); } }"));

        AssertHasDiagnostic(diagnostics, "OGAF005");
    }

    [TestMethod]
    public void AF05_Allows_Shop_To_Call_Purchase_UseCase()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { public void TryAddQuantity() { } }"),
            new SourceFile(
                "scripts/shop/EquipmentTransferCoordinator.cs",
                "public class EquipmentTransferCoordinator { public void Transfer() { } }"),
            new SourceFile(
                "scripts/shop/PurchaseItemUseCase.cs",
                "public class PurchaseItemUseCase { public void Execute(EquipmentTransferCoordinator coordinator) { coordinator.Transfer(); } }"),
            new SourceFile(
                "scripts/shop/ShopNetwork.cs",
                "public class ShopNetwork { public void Buy(PurchaseItemUseCase useCase, EquipmentTransferCoordinator coordinator) { useCase.Execute(coordinator); } }"));

        AssertNoDiagnostic(diagnostics, "OGAF005");
    }

    [TestMethod]
    public void AF08_Reports_GlobalNamespace_CharacterInventory_Reference_To_ViewController()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { private ShopViewController _view = null!; }"),
            new SourceFile(
                "scripts/ui/ShopViewController.cs",
                "public class ShopViewController { }"));

        AssertHasDiagnostic(diagnostics, "OGAF008");
    }

    [TestMethod]
    public void AF08_Resolves_Aliased_UI_Type_Through_Semantic_Model()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "using ShopUi = ShopViewController; public class CharacterInventory { private ShopUi _view = null!; }"),
            new SourceFile(
                "scripts/ui/ShopViewController.cs",
                "public class ShopViewController { }"));

        AssertHasDiagnostic(diagnostics, "OGAF008");
    }

    [TestMethod]
    public void AF08_Allows_GlobalNamespace_CharacterInventory_Reference_To_ItemDefinition()
    {
        ImmutableArray<Diagnostic> diagnostics = Analyze(
            new SourceFile(
                "scripts/character/CharacterInventory.cs",
                "public class CharacterInventory { private ItemDefinition _item = null!; }"),
            new SourceFile(
                "scripts/items/ItemDefinition.cs",
                "public class ItemDefinition { }"));

        AssertNoDiagnostic(diagnostics, "OGAF008");
    }

    private static ImmutableArray<Diagnostic> Analyze(params SourceFile[] files)
    {
        SyntaxTree[] syntaxTrees = files
            .Select(file => CSharpSyntaxTree.ParseText(
                SourceText.From(file.Source, Encoding.UTF8),
                path: file.Path))
            .ToArray();

        string trustedAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
            ?? throw new InvalidOperationException("The runtime did not expose trusted platform assemblies.");

        MetadataReference[] references = trustedAssemblies
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToArray();

        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "ArchitectureAnalyzerFixture",
            syntaxTrees: syntaxTrees,
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        string contractPath = Path.Combine(AppContext.BaseDirectory, ".agent-contract.yaml");
        string contractText = File.ReadAllText(contractPath);
        var additionalFiles = ImmutableArray.Create<AdditionalText>(
            new InlineAdditionalText(contractPath, contractText));
        var analyzerOptions = new AnalyzerOptions(additionalFiles);

        return compilation
            .WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new ArchitectureFitnessAnalyzer()),
                analyzerOptions)
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
    }

    private static void AssertHasDiagnostic(ImmutableArray<Diagnostic> diagnostics, string id)
    {
        Assert.IsTrue(
            diagnostics.Any(diagnostic => diagnostic.Id == id),
            $"Expected {id}, received: {string.Join(Environment.NewLine, diagnostics.Select(d => d.ToString()))}");
    }

    private static void AssertNoDiagnostic(ImmutableArray<Diagnostic> diagnostics, string id)
    {
        Assert.IsFalse(
            diagnostics.Any(diagnostic => diagnostic.Id == id),
            $"Did not expect {id}, received: {string.Join(Environment.NewLine, diagnostics.Select(d => d.ToString()))}");
    }

    private sealed record SourceFile(string Path, string Source);

    private sealed class InlineAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(content, Encoding.UTF8);
    }
}
