// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DonO.Core.Disks;

/// <summary>How sure DonO is of what an attribute means. Ordered from least to most sure.</summary>
public enum SmartInfoStatus
{
    /// <summary>Not in the dataset at all.</summary>
    Unknown,

    /// <summary>In the dataset, but not standard: inferred, single source, or the vendor publishes nothing.</summary>
    Unverified,

    /// <summary>The common meaning, from smartmontools or Wikipedia.</summary>
    Common,

    /// <summary>Seen on real disks.</summary>
    Observed,

    /// <summary>Published by the vendor.</summary>
    Vendor,
}

/// <summary>The counters DonO follows, each read from the first attribute of its list that the disk reports.</summary>
public enum SmartRole
{
    PowerOnHours,
    PowerCycles,
    Reallocated,
    Pending,
    OfflineUncorrectable,
    ReportedUncorrectable,
    CrcErrors,
    PowerLoss,
    Temperature,
}

/// <summary>What one SMART attribute means on one family of disks.</summary>
/// <param name="Format">How the raw value is laid out; the report decodes it (docs/disks/SMART-ATTRIBUTES.md).</param>
/// <param name="Term">Glossary entry of the report that explains the counter, if any.</param>
public sealed record SmartAttributeInfo(
    byte Id,
    string Name,
    string? Text,
    string? Term,
    string Format,
    string? Unit,
    SmartInfoStatus Status,
    IReadOnlyList<string> Sources,
    string? Note);

/// <summary>A document the dataset cites.</summary>
/// <param name="Kind">vendor, reference or observed.</param>
public sealed record SmartReference(string Key, string Title, string? Url, string Kind, string? Note);

/// <summary>A family of disks whose attributes differ from the common meaning.</summary>
/// <param name="Covers">The models it covers, in words.</param>
/// <param name="Base">Family whose entries this one starts from.</param>
/// <param name="Roles">Counters read from other attributes than the common ones; an empty list means the family has none.</param>
/// <param name="Attributes">Entries that replace the common ones, as written in the dataset (fields left out are kept).</param>
public sealed record SmartFamily(
    string Id,
    string Name,
    string Vendor,
    string Covers,
    IReadOnlyList<DiskKind> Kinds,
    IReadOnlyList<string> Models,
    string? Base,
    SmartInfoStatus Status,
    IReadOnlyList<string> Sources,
    string? Note,
    IReadOnlyDictionary<SmartRole, IReadOnlyList<byte>> Roles,
    IReadOnlyList<SmartAttributeInfo> Attributes);

/// <summary>Why an attribute named as the power-loss counter was not used as one.</summary>
public enum PowerLossSetAside
{
    None,

    /// <summary>Hard disk whose C0 holds exactly the load/unload count of C1: it counts head unloads.</summary>
    SameAsLoadCycles,

    /// <summary>More power losses than power-ons, which cannot be.</summary>
    MoreThanPowerCycles,
}

/// <summary>The power-loss counter of one disk.</summary>
/// <param name="Counter">The attribute that counts power lost without warning, or null.</param>
/// <param name="SetAside">The attribute that should have, when its value showed it counts something else.</param>
public sealed record SmartPowerLoss(SmartAttribute? Counter, SmartAttribute? SetAside, PowerLossSetAside Reason);

/// <summary>The meaning of every attribute on one disk: common meaning, then its kind, then its family.</summary>
public sealed class SmartProfile
{
    private readonly IReadOnlyDictionary<byte, SmartAttributeInfo> attributes;
    private readonly IReadOnlyDictionary<SmartRole, IReadOnlyList<byte>> roles;

    internal SmartProfile(DiskKind kind, SmartFamily? family, IReadOnlyDictionary<byte, SmartAttributeInfo> attributes, IReadOnlyDictionary<SmartRole, IReadOnlyList<byte>> roles)
    {
        Kind = kind;
        Family = family;
        this.attributes = attributes;
        this.roles = roles;
    }

    public DiskKind Kind { get; }

    /// <summary>The family the model belongs to, or null when only the common meaning is known.</summary>
    public SmartFamily? Family { get; }

    /// <summary>What the attribute means here; an attribute missing from the dataset is <see cref="SmartInfoStatus.Unknown"/>.</summary>
    public SmartAttributeInfo Describe(byte id) => attributes.TryGetValue(id, out var info) ? info : SmartCatalog.UnknownAttribute(id);

    /// <summary>The attributes a counter is read from, in order of preference.</summary>
    public IReadOnlyList<byte> IdsFor(SmartRole role) => roles.TryGetValue(role, out var ids) ? ids : [];

    public bool Has(SmartRole role) => IdsFor(role).Count > 0;

    /// <summary>The first attribute of the role the table reports.</summary>
    public SmartAttribute? Find(SmartTable table, SmartRole role)
    {
        foreach (var id in IdsFor(role))
        {
            if (table.Find(id) is { } attribute)
            {
                return attribute;
            }
        }

        return null;
    }

    /// <summary>
    /// The power-loss counter, checked against the disk's own numbers: whatever the dataset says, a hard disk whose C0
    /// equals its load/unload count (C1), or any count above the power-on count, is not counting power loss.
    /// </summary>
    public SmartPowerLoss PowerLoss(SmartTable table)
    {
        if (Find(table, SmartRole.PowerLoss) is not { } attribute)
        {
            return new SmartPowerLoss(null, null, PowerLossSetAside.None);
        }

        var value = SmartTable.Low32(attribute);
        if (Kind == DiskKind.HardDisk && attribute.Id == SmartId.PowerOffRetracts && value > 0
            && table.Find(SmartId.LoadCycles) is { } loads && SmartTable.Low32(loads) == value)
        {
            return new SmartPowerLoss(null, attribute, PowerLossSetAside.SameAsLoadCycles);
        }

        if (Find(table, SmartRole.PowerCycles) is { } cycles && value > SmartTable.Low32(cycles))
        {
            return new SmartPowerLoss(null, attribute, PowerLossSetAside.MoreThanPowerCycles);
        }

        return new SmartPowerLoss(attribute, null, PowerLossSetAside.None);
    }
}

/// <summary>
/// The dataset of SMART attribute meanings by vendor and model family, embedded from smart-attributes.json.
/// Every entry carries its status and sources, so that the report can say how sure the reading is.
/// </summary>
public sealed class SmartCatalog
{
    private const string ResourceName = "DonO.Core.Disks.smart-attributes.json";

    /// <summary>The formats the report knows how to decode.</summary>
    public static readonly IReadOnlySet<string> Formats = new HashSet<string>(StringComparer.Ordinal)
    {
        "count", "hours", "minutes", "temperature", "temperatureMaxMin", "errorsAndOps", "spinUp", "timeouts",
        "lba", "gib", "mib32", "percentRemaining", "percentUsed", "maxAvg", "score", "vendor",
    };

    private static readonly Lazy<SmartCatalog> Embedded = new(LoadEmbedded);

    private readonly IReadOnlyDictionary<DiskKind, LayerDto> kinds;
    private readonly LayerDto generic;
    private readonly IReadOnlyList<(SmartFamily Family, Regex[] Models, LayerDto Layer)> families;
    private readonly ConcurrentDictionary<(string Model, DiskKind Kind), SmartProfile> profiles = new();

    private SmartCatalog(IReadOnlyDictionary<string, SmartReference> sources, LayerDto generic, IReadOnlyDictionary<DiskKind, LayerDto> kinds,
        IReadOnlyList<(SmartFamily Family, Regex[] Models, LayerDto Layer)> families)
    {
        Sources = sources;
        this.generic = generic;
        this.kinds = kinds;
        this.families = families;
        Common = Merge(new Dictionary<byte, SmartAttributeInfo>(), generic.Attributes);
        KindAttributes = kinds.ToDictionary(k => k.Key, k => (IReadOnlyList<SmartAttributeInfo>)[.. Overrides(k.Value.Attributes)]);
        Families = [.. families.Select(f => f.Family)];
    }

    public static SmartCatalog Default => Embedded.Value;

    public IReadOnlyDictionary<string, SmartReference> Sources { get; }

    /// <summary>The common meaning of each attribute, whatever the disk.</summary>
    public IReadOnlyDictionary<byte, SmartAttributeInfo> Common { get; }

    /// <summary>Entries that differ on hard disks or on SSDs, as written in the dataset.</summary>
    public IReadOnlyDictionary<DiskKind, IReadOnlyList<SmartAttributeInfo>> KindAttributes { get; }

    /// <summary>Families in matching order: the first whose model pattern matches wins.</summary>
    public IReadOnlyList<SmartFamily> Families { get; }

    internal static SmartAttributeInfo UnknownAttribute(byte id) =>
        new(id, "Chỉ số riêng của hãng", null, null, "vendor", null, SmartInfoStatus.Unknown, [], null);

    /// <summary>The profile of a disk model. Models behind SAS cards arrive cut to 16 characters; the patterns allow for it.</summary>
    public SmartProfile Resolve(string model, DiskKind kind) => profiles.GetOrAdd((model.Trim(), kind), key => Build(key.Model, key.Kind));

    /// <summary>Parses and checks a dataset. Throws <see cref="InvalidDataException"/> on any entry DonO could not use.</summary>
    public static SmartCatalog Parse(string json)
    {
        var dto = JsonSerializer.Deserialize<CatalogDto>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        }) ?? throw new InvalidDataException("Bộ dữ liệu SMART rỗng.");

        var sources = (dto.Sources ?? []).ToDictionary(s => s.Key, s => new SmartReference(s.Key, s.Value.Title, s.Value.Url, s.Value.Kind, s.Value.Note));
        var generic = dto.Generic ?? throw new InvalidDataException("Bộ dữ liệu SMART thiếu mục generic.");
        Check("generic", generic, sources, complete: true);

        var kinds = new Dictionary<DiskKind, LayerDto>();
        foreach (var (name, layer) in dto.Kinds ?? [])
        {
            var kind = Enum.Parse<DiskKind>(name);
            Check(name, layer, sources, complete: true);
            kinds[kind] = layer;
        }

        var common = Merge(new Dictionary<byte, SmartAttributeInfo>(), generic.Attributes);
        var families = new List<(SmartFamily, Regex[], LayerDto)>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var all = dto.Families ?? [];
        foreach (var f in all)
        {
            if (!ids.Add(f.Id))
            {
                throw new InvalidDataException($"Họ ổ {f.Id} khai báo hai lần.");
            }

            var layer = new LayerDto(f.Roles, f.Attributes);
            Check(f.Id, layer, sources, complete: false);
            CheckSources(f.Id, f.Sources, sources);
            if (f.Base is not null && BaseDepth(f, all) < 0)
            {
                throw new InvalidDataException($"Họ ổ {f.Id} dựa trên {f.Base}: không có trong bộ dữ liệu, hoặc dựa vòng tròn.");
            }

            // An entry that only adds a note or a source keeps the common name and layout; the glossary shows them whole.
            var kindLayer = f.Kinds.Count == 1 && kinds.TryGetValue(Enum.Parse<DiskKind>(f.Kinds[0]), out var k) ? k : null;
            var known = Merge(new Dictionary<byte, SmartAttributeInfo>(common), kindLayer?.Attributes);
            var written = Overrides(layer.Attributes).Select(a => known.TryGetValue(a.Id, out var c)
                ? a with { Name = a.Name.Length > 0 ? a.Name : c.Name, Format = a.Format.Length > 0 ? a.Format : c.Format, Text = a.Text ?? c.Text, Term = a.Term ?? c.Term, Unit = a.Unit ?? c.Unit }
                : a.Name.Length > 0 && a.Format.Length > 0 ? a : throw new InvalidDataException($"{f.Id}/{a.Id:X2}: chỉ số mới phải có name và format."));

            var models = f.Models.Select(m => new Regex(m, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))).ToArray();
            var family = new SmartFamily(f.Id, f.Name, f.Vendor, f.Covers, [.. f.Kinds.Select(Enum.Parse<DiskKind>)], f.Models, f.Base,
                ParseStatus(f.Id, f.Status), f.Sources ?? [], f.Note, Roles(layer.Roles), [.. written]);
            families.Add((family, models, layer));
        }

        return new SmartCatalog(sources, generic, kinds, families);
    }

    /// <summary>How many families lie under this one, or -1 when a base is missing or the chain loops.</summary>
    private static int BaseDepth(FamilyDto family, List<FamilyDto> all)
    {
        var depth = 0;
        for (var f = family; f.Base is not null; depth++)
        {
            var next = all.FirstOrDefault(o => o.Id == f.Base);
            if (next is null || depth > all.Count)
            {
                return -1;
            }

            f = next;
        }

        return depth;
    }

    private static SmartCatalog LoadEmbedded()
    {
        using var stream = typeof(SmartCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Thiếu tài nguyên {ResourceName}.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private SmartProfile Build(string model, DiskKind kind)
    {
        var match = families.FirstOrDefault(f => (kind == DiskKind.Unknown || f.Family.Kinds.Contains(kind)) && f.Models.Any(r => r.IsMatch(model)));
        var family = match.Family;

        // A disk whose kind could not be told takes the kind of its family, when the family has one.
        var effective = kind == DiskKind.Unknown && family is { Kinds.Count: 1 } ? family.Kinds[0] : kind;
        var layers = new List<LayerDto> { generic };
        if (kinds.TryGetValue(effective, out var kindLayer))
        {
            layers.Add(kindLayer);
        }

        if (family is not null)
        {
            var chain = new List<LayerDto>();
            for (var f = match; f.Family is not null; f = families.FirstOrDefault(o => o.Family.Id == f.Family.Base))
            {
                chain.Insert(0, f.Layer);
            }

            layers.AddRange(chain);
        }

        var attributes = new Dictionary<byte, SmartAttributeInfo>();
        var roles = new Dictionary<SmartRole, IReadOnlyList<byte>>();
        foreach (var layer in layers)
        {
            Merge(attributes, layer.Attributes);
            foreach (var (role, list) in Roles(layer.Roles))
            {
                roles[role] = list;
            }
        }

        return new SmartProfile(effective, family, attributes, roles);
    }

    private static Dictionary<byte, SmartAttributeInfo> Merge(Dictionary<byte, SmartAttributeInfo> into, Dictionary<string, AttributeDto>? layer)
    {
        foreach (var (key, a) in layer ?? [])
        {
            var id = ParseId(key);
            into[id] = into.TryGetValue(id, out var was)
                ? was with
                {
                    Name = a.Name ?? was.Name,
                    Text = a.Text ?? was.Text,
                    Term = a.Term ?? was.Term,
                    Format = a.Format ?? was.Format,
                    Unit = a.Unit ?? was.Unit,
                    Status = a.Status is null ? was.Status : ParseStatus(key, a.Status),
                    Sources = a.Sources ?? was.Sources,
                    Note = a.Note ?? was.Note,
                }
                : ToInfo(id, a);
        }

        return into;
    }

    private static IEnumerable<SmartAttributeInfo> Overrides(Dictionary<string, AttributeDto>? layer) =>
        (layer ?? []).Select(p => ToInfo(ParseId(p.Key), p.Value)).OrderBy(a => a.Id);

    private static SmartAttributeInfo ToInfo(byte id, AttributeDto a) =>
        new(id, a.Name ?? "", a.Text, a.Term, a.Format ?? "", a.Unit, a.Status is null ? SmartInfoStatus.Unknown : ParseStatus(id.ToString("X2", CultureInfo.InvariantCulture), a.Status),
            a.Sources ?? [], a.Note);

    private static Dictionary<SmartRole, IReadOnlyList<byte>> Roles(Dictionary<string, List<string>>? roles) =>
        (roles ?? []).ToDictionary(r => Enum.Parse<SmartRole>(r.Key, ignoreCase: true), r => (IReadOnlyList<byte>)[.. r.Value.Select(ParseId)]);

    private static void Check(string where, LayerDto layer, IReadOnlyDictionary<string, SmartReference> sources, bool complete)
    {
        foreach (var (role, list) in layer.Roles ?? [])
        {
            if (!Enum.TryParse<SmartRole>(role, ignoreCase: true, out _))
            {
                throw new InvalidDataException($"{where}: vai trò {role} không có trong DonO.");
            }

            list.ForEach(id => ParseId(id));
        }

        foreach (var (key, a) in layer.Attributes ?? [])
        {
            ParseId(key);
            var at = $"{where}/{key}";

            // Whoever changes a meaning says how sure it is and where it comes from.
            if (a.Status is null || a.Sources is null)
            {
                throw new InvalidDataException($"{at}: thiếu status hoặc sources.");
            }

            ParseStatus(at, a.Status);
            CheckSources(at, a.Sources, sources);
            if (complete && (string.IsNullOrWhiteSpace(a.Name) || a.Format is null))
            {
                throw new InvalidDataException($"{at}: thiếu name hoặc format.");
            }

            if (a.Format is not null && !Formats.Contains(a.Format))
            {
                throw new InvalidDataException($"{at}: định dạng {a.Format} không có trong DonO.");
            }
        }
    }

    private static void CheckSources(string where, List<string>? keys, IReadOnlyDictionary<string, SmartReference> sources)
    {
        foreach (var key in keys ?? [])
        {
            if (!sources.ContainsKey(key))
            {
                throw new InvalidDataException($"{where}: nguồn {key} không có trong mục sources.");
            }
        }
    }

    private static byte ParseId(string hex) =>
        hex.Length == 2 && byte.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id) && id != 0
            ? id
            : throw new InvalidDataException($"ID SMART {hex} phải là 2 chữ số hex.");

    private static SmartInfoStatus ParseStatus(string where, string status) => status switch
    {
        "vendor" => SmartInfoStatus.Vendor,
        "observed" => SmartInfoStatus.Observed,
        "common" => SmartInfoStatus.Common,
        "unverified" => SmartInfoStatus.Unverified,
        _ => throw new InvalidDataException($"{where}: mức tin cậy {status} không có trong DonO."),
    };

    private sealed record CatalogDto(Dictionary<string, SourceDto>? Sources, LayerDto? Generic, Dictionary<string, LayerDto>? Kinds, List<FamilyDto>? Families);

    private sealed record SourceDto(string Title, string? Url, string Kind, string? Note);

    private sealed record LayerDto(Dictionary<string, List<string>>? Roles, Dictionary<string, AttributeDto>? Attributes);

    private sealed record AttributeDto(string? Name, string? Text, string? Term, string? Format, string? Unit, string? Status, List<string>? Sources, string? Note);

    private sealed record FamilyDto(
        string Id,
        string Name,
        string Vendor,
        string Covers,
        List<string> Kinds,
        List<string> Models,
        string? Base,
        string Status,
        List<string>? Sources,
        string? Note,
        Dictionary<string, List<string>>? Roles,
        Dictionary<string, AttributeDto>? Attributes);
}
