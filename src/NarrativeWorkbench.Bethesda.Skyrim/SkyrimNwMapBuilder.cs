using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using NarrativeWorkbench.Bethesda.Papyrus;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed record SkyrimNwMapBuildRequest(
    string PluginPath,
    string NwrefPath,
    string PapyrusCatalogPath,
    string PapyrusSourceDirectory);

public sealed record SkyrimNwMapBuildResult(
    SkyrimNwMapDocument Document,
    TimeSpan Duration,
    long RecordsExamined,
    long VmadOwnersExamined,
    int SourceFilesExamined);

public sealed class SkyrimNwMapBuilder
{
    public async Task<SkyrimNwMapBuildResult> BuildAsync(
        SkyrimNwMapBuildRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var started = DateTime.UtcNow;
        var pluginPath = Path.GetFullPath(request.PluginPath);
        var nwrefPath = Path.GetFullPath(request.NwrefPath);
        var catalogPath = Path.GetFullPath(request.PapyrusCatalogPath);
        var sourceDirectory = Path.GetFullPath(request.PapyrusSourceDirectory);
        var nwref = await new NwrefReader().ReadAsync(nwrefPath, cancellationToken);
        var pluginFingerprint = await NwrefSourceFingerprinter.CalculateAsync(
            pluginPath, cancellationToken);
        ValidateInput(pluginPath, nwref, pluginFingerprint);
        var catalogResult = await new PapyrusCatalogLoader().LoadAsync(
            catalogPath, cancellationToken);
        if (!catalogResult.IsAvailable)
            throw new InvalidDataException(catalogResult.Diagnostic
                ?? "The Papyrus catalog is unavailable.");
        var nwrefHash = await HashAsync(nwrefPath, cancellationToken);
        var catalogHash = await HashAsync(catalogPath, cancellationToken);
        var scan = await Task.Run(() => Scan(pluginPath, nwref,
            catalogResult.Catalog!, pluginFingerprint.Sha256, cancellationToken),
            cancellationToken);
        var sourceScan = await new SkyrimPapyrusSourceObservationScanner().ScanAsync(
            sourceDirectory, pluginFingerprint.Sha256, catalogResult.Catalog!,
            scan.Observations, cancellationToken);
        var relationships = scan.Relationships.Concat(sourceScan.Relationships).ToArray();
        var dimensions = new SkyrimNwMapCompleteness(
            scan.Completeness.Dimensions.Concat(sourceScan.Completeness).ToArray());
        var header = new SkyrimNwMapHeader(
            SkyrimNwMapFormat.CurrentVersion,
            SkyrimNwMapFormat.ScannerSemanticsVersion,
            "SkyrimSE",
            Path.GetFileName(pluginPath),
            pluginFingerprint.FileSize,
            pluginFingerprint.Sha256,
            nwref.Header.FormatVersion,
            nwrefHash,
            catalogHash,
            scan.Observations.Count,
            relationships.Length,
            sourceScan.CorpusSha256,
            sourceScan.FileCount,
            sourceScan.Observations.Count);
        var document = new SkyrimNwMapDocument(header, scan.Observations,
            relationships, dimensions,
            scan.Diagnostics.Concat(sourceScan.Diagnostics).ToArray(),
            sourceScan.Observations);
        SkyrimNwMapValidator.Validate(document);
        return new SkyrimNwMapBuildResult(document,
            DateTime.UtcNow - started, scan.Records, scan.VmadOwners,
            sourceScan.FileCount);
    }

    private static void ValidateInput(string pluginPath, NwrefDocument nwref,
        NwrefSourceFingerprint fingerprint)
    {
        if (!Path.GetFileName(pluginPath).Equals(nwref.Header.SourcePluginFilename,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected plugin filename does not match the NWREF source filename.");
        if (fingerprint.FileSize != nwref.Header.SourceFileSize
            || !fingerprint.Sha256.Equals(nwref.Header.SourceSha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected plugin fingerprint does not match the NWREF source fingerprint.");
    }

    private static ScanResult Scan(string path, NwrefDocument nwref,
        PapyrusCatalog catalog, string sourceHash, CancellationToken cancellationToken)
    {
        if (!ModKey.TryFromNameAndExtension(Path.GetFileName(path), out var modKey))
            throw new InvalidDataException("The source path is not a Skyrim plugin.");
        using var mod = SkyrimMod.Create(SkyrimRelease.SkyrimSE)
            .FromPath(new ModPath(modKey, path)).Construct();
        var knownIdentities = nwref.Identities.Select(value => value.SourceIdentity)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var builder = new ObservationBuilder(sourceHash, catalog, knownIdentities);
        long records = 0;
        long vmadOwners = 0;
        foreach (var record in mod.EnumerateMajorRecords())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.FormKey.ModKey != modKey) continue;
            records++;
            if (record is not IHaveVirtualMachineAdapterGetter scripted
                || scripted.VirtualMachineAdapter is null)
                continue;
            vmadOwners++;
            builder.Map(record, scripted.VirtualMachineAdapter);
        }
        return builder.Build(records, vmadOwners);
    }

    private static async Task<string> HashAsync(string path,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.Read, 65536, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private sealed class ObservationBuilder
    {
        private readonly string _sourceHash;
        private readonly PapyrusCatalog _catalog;
        private readonly HashSet<string> _identities;
        private readonly List<SkyrimPapyrusObservation> _observations = [];
        private readonly List<SkyrimPapyrusRelationship> _relationships = [];
        private readonly List<SkyrimNwMapDiagnostic> _diagnostics = [];
        private long _scripts;
        private long _properties;
        private long _fragments;
        private long _identityExamined;
        private long _identityResolved;
        private long _catalogExamined;
        private long _catalogResolved;
        private long _unsupportedProperties;

        public ObservationBuilder(string sourceHash, PapyrusCatalog catalog,
            HashSet<string> identities)
        {
            _sourceHash = sourceHash;
            _catalog = catalog;
            _identities = identities;
        }

        public void Map(IMajorRecordGetter owner, IAVirtualMachineAdapterGetter adapter)
        {
            var ownerId = owner.FormKey.ToString();
            var ownerType = owner.Registration.ClassType.Name;
            for (var scriptIndex = 0; scriptIndex < adapter.Scripts.Count; scriptIndex++)
                MapScript(ownerId, ownerType, adapter.Scripts[scriptIndex],
                    $"scripts/{scriptIndex}", scriptIndex, false);

            switch (adapter)
            {
                case IQuestAdapterGetter quest:
                    for (var i = 0; i < quest.Fragments.Count; i++)
                    {
                        var value = quest.Fragments[i];
                        AddFragment(ownerId, ownerType, value.ScriptName,
                            value.FragmentName, $"quest/stage/{value.Stage}/{value.StageIndex}/{i}", i);
                    }
                    for (var aliasIndex = 0; aliasIndex < quest.Aliases.Count; aliasIndex++)
                    {
                        var alias = quest.Aliases[aliasIndex];
                        for (var scriptIndex = 0; scriptIndex < alias.Scripts.Count; scriptIndex++)
                            MapScript(ownerId, ownerType, alias.Scripts[scriptIndex],
                                $"quest/aliases/{aliasIndex}/scripts/{scriptIndex}", scriptIndex, true);
                    }
                    break;
                case IDialogResponsesAdapterGetter dialogue:
                    MapStandardFragments(ownerId, ownerType, dialogue.ScriptFragments,
                        "dialogue");
                    break;
                case ISceneAdapterGetter scene:
                    MapStandardFragments(ownerId, ownerType, scene.ScriptFragments, "scene");
                    if (scene.ScriptFragments is { } sceneFragments)
                        for (var i = 0; i < sceneFragments.PhaseFragments.Count; i++)
                        {
                            var value = sceneFragments.PhaseFragments[i];
                            AddFragment(ownerId, ownerType, value.ScriptName,
                                value.FragmentName, $"scene/phase/{value.Index}/{i}", i);
                        }
                    break;
                case IPackageAdapterGetter package:
                    if (package.ScriptFragments is { } packageFragments)
                    {
                        AddFragment(ownerId, ownerType, packageFragments.FileName,
                            packageFragments.OnBegin?.FragmentName, "package/onBegin", 0);
                        AddFragment(ownerId, ownerType, packageFragments.FileName,
                            packageFragments.OnEnd?.FragmentName, "package/onEnd", 1);
                        AddFragment(ownerId, ownerType, packageFragments.FileName,
                            packageFragments.OnChange?.FragmentName, "package/onChange", 2);
                    }
                    break;
                case IPerkAdapterGetter perk when perk.ScriptFragments is { } perkFragments:
                    for (var i = 0; i < perkFragments.Fragments.Count; i++)
                    {
                        var value = perkFragments.Fragments[i];
                        AddFragment(ownerId, ownerType, value.ScriptName,
                            value.FragmentName, $"perk/{value.FragmentIndex}/{i}", i);
                    }
                    break;
            }
        }

        private void MapStandardFragments(string ownerId, string ownerType,
            IScriptFragmentsGetter? fragments, string path)
        {
            if (fragments is null) return;
            AddFragment(ownerId, ownerType, fragments.FileName,
                fragments.OnBegin?.FragmentName, $"{path}/onBegin", 0);
            AddFragment(ownerId, ownerType, fragments.FileName,
                fragments.OnEnd?.FragmentName, $"{path}/onEnd", 1);
        }

        private string MapScript(string ownerId, string ownerType,
            IScriptEntryGetter script, string path, int ordinal, bool alias)
        {
            _scripts++;
            var resolved = _catalog.TryGetScript(script.Name, out var catalogScript);
            _catalogExamined++;
            if (resolved) _catalogResolved++;
            var symbol = Symbol(script.Name, $"skyrimse:{script.Name.ToLowerInvariant()}", resolved);
            var id = AddObservation(SkyrimPapyrusObservationKind.ScriptAttachment,
                ownerId, ownerType, path, ordinal, symbol, null, null, null,
                SkyrimNwMapResolutionState.NotApplicable);
            AddRelationship(alias ? SkyrimPapyrusRelationshipKind.QuestAliasOwnsScript
                : SkyrimPapyrusRelationshipKind.RecordAttachesScript, id, null, ownerId);
            for (var i = 0; i < script.Properties.Count; i++)
                MapProperty(ownerId, ownerType, script.Name, catalogScript,
                    script.Properties[i], $"{path}/properties/{i}", i, id);
            return id;
        }

        private void MapProperty(string ownerId, string ownerType, string scriptName,
            PapyrusCatalogScript? catalogScript, IScriptPropertyGetter property,
            string path, int ordinal, string scriptObservationId)
        {
            _properties++;
            var propertyType = PropertyType(property);
            if (propertyType == "Unsupported")
            {
                _unsupportedProperties++;
                _diagnostics.Add(new SkyrimNwMapDiagnostic(
                    SkyrimNwMapDiagnosticSeverity.Warning,
                    "PROPERTY_UNSUPPORTED",
                    $"VMAD property type '{property.GetType().Name}' is not supported by scanner semantics v{SkyrimNwMapFormat.ScannerSemanticsVersion}.",
                    $"{ownerId}/{path}"));
            }
            var resolved = TryResolveProperty(catalogScript, property.Name);
            _catalogExamined++;
            if (resolved) _catalogResolved++;
            var symbol = Symbol(property.Name,
                $"skyrimse:{scriptName.ToLowerInvariant()}.{property.Name.ToLowerInvariant()}", resolved);
            var propertyId = AddObservation(SkyrimPapyrusObservationKind.PropertyBinding,
                ownerId, ownerType, path, ordinal, symbol, propertyType, null,
                null, SkyrimNwMapResolutionState.NotApplicable);
            AddRelationship(SkyrimPapyrusRelationshipKind.ScriptBindsProperty,
                propertyId, scriptObservationId, null);
            foreach (var value in PropertyValues(property))
            {
                var referenceState = SkyrimNwMapResolutionState.NotApplicable;
                if (value.Reference is not null)
                {
                    _identityExamined++;
                    referenceState = value.Reference.Equals(FormKey.Null.ToString(), StringComparison.OrdinalIgnoreCase)
                        ? SkyrimNwMapResolutionState.Absent
                        : _identities.Contains(value.Reference)
                            ? SkyrimNwMapResolutionState.Resolved
                            : SkyrimNwMapResolutionState.Unresolved;
                    if (referenceState == SkyrimNwMapResolutionState.Resolved) _identityResolved++;
                }
                var elementId = AddObservation(value.Reference is null
                        ? SkyrimPapyrusObservationKind.PropertyElement
                        : SkyrimPapyrusObservationKind.ObjectReferenceBinding,
                    ownerId, ownerType, $"{path}/{value.Index}", value.Index, symbol,
                    value.Type, value.Value, value.Reference, referenceState);
                AddRelationship(value.Reference is null
                        ? SkyrimPapyrusRelationshipKind.ScriptBindsProperty
                        : SkyrimPapyrusRelationshipKind.PropertyReferencesIdentity,
                    elementId, value.Reference is null ? propertyId : null,
                    value.Reference);
            }
        }

        private bool TryResolveProperty(PapyrusCatalogScript? script, string name)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (script is not null && seen.Add(script.Name))
            {
                if (script.Properties.ContainsKey(name)) return true;
                script = script.BaseScript is { } parent
                    && _catalog.TryGetScript(parent, out var baseScript) ? baseScript : null;
            }
            return false;
        }

        private void AddFragment(string ownerId, string ownerType, string? scriptName,
            string? fragmentName, string path, int ordinal)
        {
            if (string.IsNullOrWhiteSpace(fragmentName)) return;
            _fragments++;
            PapyrusCatalogScript? script = null;
            var scriptResolved = !string.IsNullOrWhiteSpace(scriptName)
                && _catalog.TryGetScript(scriptName, out script);
            var callableResolved = scriptResolved && script is not null
                && (script.Functions.ContainsKey(fragmentName)
                    || script.Events.ContainsKey(fragmentName));
            _catalogExamined++;
            if (callableResolved) _catalogResolved++;
            var spelling = string.IsNullOrWhiteSpace(scriptName)
                ? fragmentName : $"{scriptName}.{fragmentName}";
            var normalized = $"skyrimse:{(scriptName ?? "unknown").ToLowerInvariant()}.{fragmentName.ToLowerInvariant()}()";
            var id = AddObservation(SkyrimPapyrusObservationKind.FragmentAttachment,
                ownerId, ownerType, path, ordinal,
                Symbol(spelling, normalized, callableResolved), null, null, null,
                SkyrimNwMapResolutionState.NotApplicable);
            AddRelationship(SkyrimPapyrusRelationshipKind.RecordOwnsFragment,
                id, null, ownerId);
            AddRelationship(SkyrimPapyrusRelationshipKind.AdapterSlotOwnsFragment,
                id, null, path);
            if (!string.IsNullOrWhiteSpace(scriptName))
                AddRelationship(SkyrimPapyrusRelationshipKind.FragmentBelongsToScript,
                    id, null, $"skyrimse:{scriptName.ToLowerInvariant()}");
        }

        private SkyrimPapyrusSymbolReference Symbol(string spelling,
            string identity, bool resolved) => new(spelling, identity,
            resolved ? SkyrimNwMapResolutionState.Resolved
                : SkyrimNwMapResolutionState.Unresolved);

        private string AddObservation(SkyrimPapyrusObservationKind kind,
            string ownerId, string ownerType, string path, int ordinal,
            SkyrimPapyrusSymbolReference? symbol, string? valueType,
            string? value, string? reference, SkyrimNwMapResolutionState identityState)
        {
            var id = SkyrimNwMapIdentity.CreateObservationId(_sourceHash,
                SkyrimNwMapFormat.ScannerSemanticsVersion, ownerId, path, ordinal,
                symbol?.NormalizedIdentity ?? kind.ToString());
            _observations.Add(new SkyrimPapyrusObservation(id, kind, ownerId,
                ownerType, path, ordinal, symbol, valueType, value, reference,
                identityState));
            return id;
        }

        private void AddRelationship(SkyrimPapyrusRelationshipKind kind,
            string source, string? targetObservation, string? targetIdentity)
        {
            var id = SkyrimNwMapIdentity.Create("rel", source, kind.ToString(),
                targetObservation ?? targetIdentity ?? string.Empty);
            _relationships.Add(new SkyrimPapyrusRelationship(id, kind, source,
                targetObservation, targetIdentity));
        }

        public ScanResult Build(long records, long vmadOwners)
        {
            var unresolvedCatalog = _catalogExamined - _catalogResolved;
            var unresolvedIdentity = _identityExamined - _identityResolved;
            if (unresolvedCatalog > 0)
                _diagnostics.Add(new SkyrimNwMapDiagnostic(
                    SkyrimNwMapDiagnosticSeverity.Information,
                    "CATALOG_UNRESOLVED",
                    $"{unresolvedCatalog} observed symbol(s) did not resolve through the Papyrus catalog."));
            if (unresolvedIdentity > 0)
                _diagnostics.Add(new SkyrimNwMapDiagnostic(
                    SkyrimNwMapDiagnosticSeverity.Warning,
                    "IDENTITY_UNRESOLVED",
                    $"{unresolvedIdentity} VMAD object reference(s) did not resolve through NWREF."));
            var dimensions = new[]
            {
                Dimension("RecordEnumerationCoverage", records, records),
                Dimension("AdapterCoverage", vmadOwners, vmadOwners),
                Dimension("ScriptAttachmentCoverage", _scripts, _scripts),
                Dimension("PropertyCoverage", _properties,
                    _properties - _unsupportedProperties, unsupported: _unsupportedProperties,
                    codes: _unsupportedProperties > 0 ? ["PROPERTY_UNSUPPORTED"] : []),
                Dimension("FragmentCoverage", _fragments, _fragments),
                Dimension("IdentityResolutionCoverage", _identityExamined, _identityResolved,
                    unresolvedIdentity, codes: unresolvedIdentity > 0 ? ["IDENTITY_UNRESOLVED"] : []),
                Dimension("CatalogResolutionCoverage", _catalogExamined, _catalogResolved,
                    unresolvedCatalog, codes: unresolvedCatalog > 0 ? ["CATALOG_UNRESOLVED"] : []),
                Dimension("UnsupportedStructureCoverage", _properties,
                    _properties - _unsupportedProperties, unsupported: _unsupportedProperties,
                    codes: _unsupportedProperties > 0 ? ["PROPERTY_UNSUPPORTED"] : []),
                Dimension("MalformedDataCoverage", vmadOwners, vmadOwners),
            };
            return new ScanResult(_observations, _relationships,
                new SkyrimNwMapCompleteness(dimensions), _diagnostics,
                records, vmadOwners);
        }

        private static SkyrimNwMapCompletenessDimension Dimension(string name,
            long examined, long mapped, long unresolved = 0, long unsupported = 0,
            long malformed = 0, IReadOnlyList<string>? codes = null) => new(
                name, examined, mapped, unresolved, unsupported, malformed,
                unsupported > 0 || malformed > 0 || unresolved > 0
                    ? SkyrimNwMapDimensionStatus.Partial
                    : SkyrimNwMapDimensionStatus.Complete,
                codes ?? []);

        private static string PropertyType(IScriptPropertyGetter value) => value switch
        {
            IScriptBoolPropertyGetter => "Bool",
            IScriptFloatPropertyGetter => "Float",
            IScriptIntPropertyGetter => "Int",
            IScriptStringPropertyGetter => "String",
            IScriptObjectPropertyGetter => "Object",
            IScriptBoolListPropertyGetter => "Bool[]",
            IScriptFloatListPropertyGetter => "Float[]",
            IScriptIntListPropertyGetter => "Int[]",
            IScriptStringListPropertyGetter => "String[]",
            IScriptObjectListPropertyGetter => "Object[]",
            _ => "Unsupported",
        };

        private static IEnumerable<PropertyValue> PropertyValues(IScriptPropertyGetter value)
        {
            switch (value)
            {
                case IScriptBoolPropertyGetter item: yield return Scalar("Bool", item.Data); break;
                case IScriptFloatPropertyGetter item: yield return Scalar("Float", item.Data); break;
                case IScriptIntPropertyGetter item: yield return Scalar("Int", item.Data); break;
                case IScriptStringPropertyGetter item: yield return Scalar("String", item.Data); break;
                case IScriptObjectPropertyGetter item:
                    yield return new PropertyValue(0, "Object",
                        item.Alias >= 0 ? $"Alias={item.Alias}" : null,
                        item.Object.FormKey.ToString()); break;
                case IScriptBoolListPropertyGetter item:
                    for (var i = 0; i < item.Data.Count; i++) yield return Scalar("Bool", item.Data[i], i); break;
                case IScriptFloatListPropertyGetter item:
                    for (var i = 0; i < item.Data.Count; i++) yield return Scalar("Float", item.Data[i], i); break;
                case IScriptIntListPropertyGetter item:
                    for (var i = 0; i < item.Data.Count; i++) yield return Scalar("Int", item.Data[i], i); break;
                case IScriptStringListPropertyGetter item:
                    for (var i = 0; i < item.Data.Count; i++) yield return Scalar("String", item.Data[i], i); break;
                case IScriptObjectListPropertyGetter item:
                    for (var i = 0; i < item.Objects.Count; i++)
                        yield return new PropertyValue(i, "Object",
                            item.Objects[i].Alias >= 0 ? $"Alias={item.Objects[i].Alias}" : null,
                            item.Objects[i].Object.FormKey.ToString());
                    break;
            }
        }

        private static PropertyValue Scalar<T>(string type, T value, int index = 0) =>
            new(index, type, Convert.ToString(value, CultureInfo.InvariantCulture), null);

        private sealed record PropertyValue(int Index, string Type,
            string? Value, string? Reference);
    }

    private sealed record ScanResult(
        IReadOnlyList<SkyrimPapyrusObservation> Observations,
        IReadOnlyList<SkyrimPapyrusRelationship> Relationships,
        SkyrimNwMapCompleteness Completeness,
        IReadOnlyList<SkyrimNwMapDiagnostic> Diagnostics,
        long Records,
        long VmadOwners);
}
