using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim.Tests;

public sealed class SkyrimScriptMapTests
{
    [Fact]
    public void MapsAttachedScriptAndQuestStageFragment()
    {
        var mod = new SkyrimMod(
            ModKey.FromNameAndExtension("Scripts.esp"),
            SkyrimRelease.SkyrimSE);
        var quest = mod.Quests.AddNew();
        quest.EditorID = "ScriptQuest";
        quest.VirtualMachineAdapter = new QuestAdapter
        {
            FileName = "QF_ScriptQuest_01000100",
        };
        quest.VirtualMachineAdapter.Scripts.Add(new ScriptEntry
        {
            Name = "ScriptQuestController",
        });
        quest.VirtualMachineAdapter.Fragments.Add(new QuestScriptFragment
        {
            Stage = 20,
            StageIndex = 1,
            ScriptName = "QF_ScriptQuest_01000100",
            FragmentName = "Fragment_1",
        });

        var map = SkyrimScriptMapMapper.Map(
            mod,
            quest,
            mod.ModKey.FileName.String);

        Assert.Equal(2, map.Nodes.Count(
            node => node.Kind == SkyrimScriptMapNodeKind.Script));
        var fragment = Assert.Single(
            map.Nodes,
            node => node.Kind == SkyrimScriptMapNodeKind.Fragment);
        Assert.Equal("QF_ScriptQuest_01000100", fragment.ScriptName);
        Assert.Equal("Fragment_1", fragment.FragmentName);
        Assert.Equal("20", fragment.Metadata["Stage"]);
        Assert.Contains(
            map.Relationships,
            relationship =>
                relationship.Kind
                    == SkyrimScriptMapRelationshipKind.OwnsFragment
                && relationship.TargetIdentifier == fragment.Identifier);
        Assert.Contains(
            map.Diagnostics,
            diagnostic => diagnostic.Message.Contains(
                "call order",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RelationshipIndexesAreDefensiveAndBidirectional()
    {
        var identity = new SkyrimTopologySourceIdentity(
            "000100:Test.esp",
            "Test.esp",
            SkyrimTopologySourceScope.PresentInSelectedPlugin);
        var owner = new SkyrimScriptMapNode(
            "owner",
            SkyrimScriptMapNodeKind.RecordOwner,
            "Owner",
            [identity]);
        var script = new SkyrimScriptMapNode(
            "script",
            SkyrimScriptMapNodeKind.Script,
            "TestScript",
            [identity],
            "TestScript");
        var relationship = new SkyrimScriptMapRelationship(
            owner.Identifier,
            SkyrimScriptMapRelationshipKind.AttachesScript,
            script.Identifier);
        var sourceNodes = new List<SkyrimScriptMapNode> { owner, script };
        var map = new SkyrimScriptMap(
            identity.Identifier,
            sourceNodes,
            [relationship],
            []);

        sourceNodes.Clear();

        Assert.Equal(2, map.Nodes.Count);
        Assert.Same(relationship, Assert.Single(map.GetOutgoing("owner")));
        Assert.Same(relationship, Assert.Single(map.GetIncoming("script")));
    }

    [Fact]
    public async Task SourceResolverFindsSourceAndReportsCompiledOnly()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var sourceDirectory = Path.Combine(directory, "Source", "Scripts");
            Directory.CreateDirectory(sourceDirectory);
            var sourcePath = Path.Combine(sourceDirectory, "ExampleScript.psc");
            await File.WriteAllTextAsync(
                sourcePath,
                "Scriptname ExampleScript\nFunction Fragment_0()\nEndFunction");
            var resolver = new SkyrimPapyrusSourceResolver();

            var resolved = await resolver.ResolveAsync(
                "examplescript",
                directory);

            Assert.Equal(
                SkyrimScriptSourceState.SourceResolved,
                resolved.State);
            Assert.Equal(sourcePath, resolved.SourcePath);
            Assert.Equal(64, resolved.Sha256?.Length);

            File.Delete(sourcePath);
            var compiledDirectory = Path.Combine(directory, "Scripts");
            Directory.CreateDirectory(compiledDirectory);
            await File.WriteAllBytesAsync(
                Path.Combine(compiledDirectory, "ExampleScript.pex"),
                [1, 2, 3]);

            var compiled = await resolver.ResolveAsync(
                "ExampleScript",
                directory);

            Assert.Equal(
                SkyrimScriptSourceState.CompiledOnly,
                compiled.State);
            Assert.Null(compiled.Content);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SourceResolverHonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => new SkyrimPapyrusSourceResolver().ResolveAsync(
                "ExampleScript",
                Path.GetTempPath(),
                cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task SourceResolverSearchesConfiguredDirectoriesRecursively()
    {
        var directory = CreateTemporaryDirectory();
        var dataDirectory = CreateTemporaryDirectory();
        try
        {
            var nested = Path.Combine(directory, "Mod", "Scripts", "Source");
            Directory.CreateDirectory(nested);
            var sourcePath = Path.Combine(nested, "NestedScript.psc");
            await File.WriteAllTextAsync(sourcePath, "Scriptname NestedScript");

            var result = await new SkyrimPapyrusSourceResolver().ResolveAsync(
                "NestedScript",
                dataDirectory,
                [directory]);

            Assert.Equal(SkyrimScriptSourceState.SourceResolved, result.State);
            Assert.Equal(sourcePath, result.SourcePath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ConfiguredSourceRootWinsOverDataDirectoryCopy()
    {
        var configuredRoot = CreateTemporaryDirectory();
        var dataDirectory = CreateTemporaryDirectory();
        try
        {
            var configuredPath = Path.Combine(
                configuredRoot,
                "Nested",
                "PriorityScript.psc");
            Directory.CreateDirectory(Path.GetDirectoryName(configuredPath)!);
            await File.WriteAllTextAsync(
                configuredPath,
                "Scriptname PriorityScript\n; configured");
            var dataRoot = Path.Combine(dataDirectory, "Source", "Scripts");
            Directory.CreateDirectory(dataRoot);
            await File.WriteAllTextAsync(
                Path.Combine(dataRoot, "PriorityScript.psc"),
                "Scriptname PriorityScript\n; data");

            var result = await new SkyrimPapyrusSourceResolver().ResolveAsync(
                "PriorityScript",
                dataDirectory,
                [configuredRoot]);

            Assert.Equal(SkyrimScriptSourceState.SourceResolved, result.State);
            Assert.Equal(configuredPath, result.SourcePath);
            Assert.Contains("configured", result.Content);
        }
        finally
        {
            Directory.Delete(configuredRoot, recursive: true);
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task FirstConfiguredRootWinsButDuplicatesInsideItRemainAmbiguous()
    {
        var firstRoot = CreateTemporaryDirectory();
        var secondRoot = CreateTemporaryDirectory();
        var dataDirectory = CreateTemporaryDirectory();
        try
        {
            var firstPath = Path.Combine(firstRoot, "OrderedScript.psc");
            await File.WriteAllTextAsync(
                firstPath,
                "Scriptname OrderedScript\n; first");
            await File.WriteAllTextAsync(
                Path.Combine(secondRoot, "OrderedScript.psc"),
                "Scriptname OrderedScript\n; second");

            var resolved = await new SkyrimPapyrusSourceResolver().ResolveAsync(
                "OrderedScript",
                dataDirectory,
                [firstRoot, secondRoot]);

            Assert.Equal(SkyrimScriptSourceState.SourceResolved, resolved.State);
            Assert.Equal(firstPath, resolved.SourcePath);

            var nested = Path.Combine(firstRoot, "Nested");
            Directory.CreateDirectory(nested);
            await File.WriteAllTextAsync(
                Path.Combine(nested, "OrderedScript.psc"),
                "Scriptname OrderedScript\n; duplicate");

            var ambiguous = await new SkyrimPapyrusSourceResolver().ResolveAsync(
                "OrderedScript",
                dataDirectory,
                [firstRoot, secondRoot]);

            Assert.Equal(SkyrimScriptSourceState.SourceAmbiguous, ambiguous.State);
            Assert.Equal(2, ambiguous.Candidates.Count);
            Assert.Contains(firstRoot, ambiguous.Diagnostic);
        }
        finally
        {
            Directory.Delete(firstRoot, recursive: true);
            Directory.Delete(secondRoot, recursive: true);
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SourceResolverRejectsInvalidUtf8WithoutReplacingText()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "LegacyScript.psc");
            await File.WriteAllBytesAsync(path, [0x46, 0x80, 0xFF]);

            var result = await new SkyrimPapyrusSourceResolver()
                .ReadExplicitAsync("LegacyScript", path);

            Assert.Equal(
                SkyrimScriptSourceState.SourceUnreadable,
                result.State);
            Assert.Null(result.Content);
            Assert.Equal(64, result.Sha256?.Length);
            Assert.Contains("not valid UTF-8", result.Diagnostic);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Function Fragment_1()", "Fragment_1", 1)]
    [InlineData("Scriptname Test\nEvent OnBegin()", "OnBegin", 2)]
    [InlineData("Function Other()", "Missing", null)]
    public void FragmentLocatorFindsOnlyNamedDeclarations(
        string source,
        string fragment,
        int? expectedLine)
    {
        Assert.Equal(
            expectedLine,
            SkyrimPapyrusFragmentLocator.FindLine(source, fragment));
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"NarrativeWorkbench-ScriptMap-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
