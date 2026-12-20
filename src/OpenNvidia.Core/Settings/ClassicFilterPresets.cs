using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenNvidia.Core.Settings;

/// <summary>Which slot family inside a game preset profile is meant.</summary>
public enum SlotGroupKind
{
    /// <summary>Game filter slots (<c>modsSlotsInfo</c>), the ones the overlay's Game Filters page edits.</summary>
    GameFilters,

    /// <summary>Photo-mode slots (<c>anselSlotsInfo</c>).</summary>
    Ansel,
}

/// <summary>Outcome of resetting a control to its recorded default.</summary>
public enum ControlResetResult
{
    /// <summary>The control had a recorded default and now holds it.</summary>
    Reset,

    /// <summary>
    /// No default is recorded (always the case for boolean controls, and for a
    /// numeric control whose <c>defaultValue</c> is missing); nothing changed.
    /// </summary>
    NoRecordedDefault,
}

/// <summary>
/// Raised when a classic-filter edit conflicts with the overlay's store rules
/// or with the metadata the store itself carries.
/// </summary>
public sealed class ClassicFilterException(string message) : Exception(message);

/// <summary>
/// Pure editing functions over the NVIDIA Overlay's filter-preset JSON document
/// (the <c>FilterPresets_v1</c> value): per-executable-path profiles holding
/// <c>modsSlotsInfo</c>/<c>anselSlotsInfo</c> slot groups whose slots hold
/// <c>filterStack.filters[]</c>.
/// </summary>
/// <remarks>
/// <para>
/// Everything here operates on a mutable <see cref="JsonObject"/> DOM in place,
/// so fields this project has not characterised survive untouched. The layout
/// and rules follow <c>references/NvFilterStudio/docs/FORMAT.md</c> lines
/// 36–158 and NvFilterStudio's Model code (MIT,
/// https://github.com/6uhrmittag/NvFilterStudio; licence at
/// <c>references/NvFilterStudio/LICENSE</c>) — in particular
/// <c>Slot.cs</c>/<c>SlotGroup.cs</c>/<c>ControlEntry.cs</c>, re-expressed
/// here as pure functions rather than a wrapper object graph.
/// </para>
/// <para>
/// Rules enforced:
/// <list type="bullet">
/// <item>Slot 0 is the overlay's "None" slot and is never editable.</item>
/// <item>Only one instance of each filter type (shader basename) per stack.</item>
/// <item>Stack cap is the catalog size (18), matching the overlay hiding its
/// add list once every offered filter type is in the stack.</item>
/// <item><c>stackIdx</c> is order data, applied low to high; edits renumber it
/// contiguously from 0 and rewrite <c>filters</c> in stack order together with
/// the stack bookkeeping fields <c>selectedFilterCount</c>,
/// <c>upButtonDisabled</c> and <c>downButtonDisabled</c>.</item>
/// <item>Sliders snap to <c>uiMinValue + k * uiStepSize</c> with the highest
/// reachable grid point at or below <c>uiMaxValue</c>; raw value is
/// <c>(maxValue - minValue) * (uiValue - uiMinValue) / (uiMaxValue - uiMinValue) + minValue</c>
/// and <c>currentValueArray</c> is kept in sync.</item>
/// <item>Bounds used for an edit come from the stored control metadata, which
/// the overlay treats as authoritative — not from the static catalog. Missing
/// or nonsensical stored metadata throws instead of being guessed.</item>
/// <item>Booleans live only in <c>currentValue</c> as a JSON boolean (plus
/// <c>currentValueArray</c> when present); no numeric field is ever written to
/// them and they have no reset target because the store records no default.</item>
/// </list>
/// </para>
/// <para>
/// <b>Slots and <c>lastSlotIdx</c>.</b> The overlay's own model gives
/// <c>modsSlotsInfo</c> four fixed slots (ids 0–3) and <c>anselSlotsInfo</c>
/// two (ids 0–1), and its deserialiser rejects a slot array of any other
/// length (<c>references/nvidia-reverse/evidence/text/e337b0db37fef702124c2ab2913d46157c249f7b58b7ca00ffc3d48f3adb5250.txt</c>,
/// line 2: <c>createEmptySlots</c>, <c>new h(2)</c>, <c>new h(b+1)</c> with
/// <c>b = 3</c>, and <c>A.slots.length !== B.slots.length</c>).
/// <c>lastSlotIdx</c> is the <i>selected</i> slot (0 = None), not a count.
/// There is therefore no add/remove-slot operation: <see cref="EnsureSlots"/>
/// only materialises missing default slots of the fixed set (never removing
/// anything), and <see cref="SetSelectedSlot"/> updates the selection.
/// </para>
/// </remarks>
public static class ClassicFilterPresets
{
    /// <summary>Top-level property holding the per-executable profiles.</summary>
    public const string PresetsProperty = "filterPresets";

    /// <summary>Game filter slot group property (the overlay's Game Filters page).</summary>
    public const string GameFiltersProperty = "modsSlotsInfo";

    /// <summary>Photo-mode slot group property.</summary>
    public const string AnselProperty = "anselSlotsInfo";

    /// <summary>Fixed number of game-filter slots (ids 0–3, 0 = None).</summary>
    public const int ModsSlotCount = 4;

    /// <summary>Fixed number of Ansel slots (ids 0–1, 0 = None).</summary>
    public const int AnselSlotCount = 2;

    private static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ------------------------------------------------------------------
    // Document
    // ------------------------------------------------------------------

    /// <summary>
    /// Parses a filter-preset document, requiring a <c>filterPresets</c> object.
    /// </summary>
    /// <exception cref="InvalidDataException">Not valid JSON or not a preset document.</exception>
    public static JsonObject Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Filter-preset document is not valid JSON.", ex);
        }

        if (node is not JsonObject root || root[PresetsProperty] is not JsonObject)
            throw new InvalidDataException("Document has no filterPresets object.");

        return root;
    }

    /// <summary>
    /// Serialises a document to the compact form the store uses, keeping
    /// non-ASCII characters raw (the overlay's own encoding) and preserving
    /// parsed number values.
    /// </summary>
    /// <exception cref="InvalidDataException">Not a preset document.</exception>
    public static string Serialize(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _ = Presets(document);
        return document.ToJsonString(CompactOptions);
    }

    private static JsonObject Presets(JsonObject document) =>
        document[PresetsProperty] as JsonObject
        ?? throw new InvalidDataException("Document has no filterPresets object.");

    /// <summary>Executable paths that have presets, in document order.</summary>
    public static IReadOnlyList<string> GameExePaths(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return [.. Presets(document).Select(pair => pair.Key)];
    }

    /// <summary>Gets a game profile by its exact executable-path key, or null.</summary>
    public static JsonObject? FindGame(JsonObject document, string exePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(exePath);
        return Presets(document)[exePath] as JsonObject;
    }

    /// <summary>
    /// Finds a game profile by executable path, tolerating case and slash
    /// differences (exact key first, then a normalised comparison).
    /// </summary>
    public static JsonObject? FindGameByPath(JsonObject document, string exePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(exePath);

        var presets = Presets(document);
        if (presets[exePath] is JsonObject exact)
            return exact;

        var wanted = NormalisePath(exePath);
        foreach ((string key, JsonNode? value) in presets)
        {
            if (value is JsonObject game &&
                string.Equals(NormalisePath(key), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return game;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds a game profile by executable file name (ignoring the directory),
    /// for matching a store entry on a machine where the game lives elsewhere.
    /// Returns the first match in document order, or null.
    /// </summary>
    public static JsonObject? FindGameByExecutable(JsonObject document, string executableName)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(executableName);

        string wanted = Path.GetFileName(executableName.Trim());
        if (wanted.Length == 0)
            return null;

        foreach ((string key, JsonNode? value) in Presets(document))
        {
            if (value is JsonObject game &&
                string.Equals(Path.GetFileName(key), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return game;
            }
        }

        return null;
    }

    /// <summary>Gets the profile for <paramref name="exePath"/>, creating an empty one if absent.</summary>
    public static JsonObject EnsureGame(JsonObject document, string exePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);

        var presets = Presets(document);
        if (presets[exePath] is JsonObject existing)
            return existing;

        var game = new JsonObject();
        presets[exePath] = game;
        return game;
    }

    private static string NormalisePath(string path) =>
        path.Trim().Replace('/', '\\').TrimEnd('\\');

    // ------------------------------------------------------------------
    // Slot groups and slots
    // ------------------------------------------------------------------

    /// <summary>The store property name for a slot group kind.</summary>
    public static string GroupProperty(SlotGroupKind kind) => kind switch
    {
        SlotGroupKind.GameFilters => GameFiltersProperty,
        SlotGroupKind.Ansel => AnselProperty,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Fixed number of slots in a group: 4 for game filters, 2 for Ansel.</summary>
    public static int SlotCountFor(SlotGroupKind kind) => kind switch
    {
        SlotGroupKind.GameFilters => ModsSlotCount,
        SlotGroupKind.Ansel => AnselSlotCount,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Gets a slot group from a game profile, or null when absent.</summary>
    public static JsonObject? GetSlotGroup(JsonObject game, SlotGroupKind kind)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game[GroupProperty(kind)] as JsonObject;
    }

    /// <summary>
    /// Gets a slot group, creating it (with the fixed default slots) if absent.
    /// </summary>
    /// <remarks>
    /// A created group selects slot 1 — the first numbered slot — matching the
    /// overlay's new-profile path; slot 0 is None. An existing group also has
    /// any missing default slots materialised via <see cref="EnsureSlots"/>.
    /// </remarks>
    public static JsonObject EnsureSlotGroup(JsonObject game, SlotGroupKind kind)
    {
        ArgumentNullException.ThrowIfNull(game);

        if (game[GroupProperty(kind)] is JsonObject existing)
        {
            EnsureSlots(existing, kind);
            return existing;
        }

        var group = new JsonObject
        {
            ["lastSlotIdx"] = 1,
            ["slots"] = new JsonArray(),
        };
        game[GroupProperty(kind)] = group;
        EnsureSlots(group, kind);
        return group;
    }

    /// <summary>
    /// Materialises the fixed slot set of a group (4 for game filters, 2 for
    /// Ansel), preserving existing slot objects and every unknown field.
    /// </summary>
    /// <remarks>
    /// The overlay's model has a fixed slot count and its deserialiser rejects
    /// any other array length, so there is no way to add slots beyond the fixed
    /// set or remove slots from it. This helper is idempotent: missing slots
    /// are created with the overlay's defaults (<c>altText</c>
    /// <c>"settings.None"</c> for id 0 and the id in decimal for the rest, an
    /// empty <c>filterStack</c> with <c>selectedFilterCount</c> 0 and both move
    /// buttons disabled); existing slots keep their identity, order is
    /// canonicalised to ascending id, and any unexpected extra array entries
    /// are kept at the end rather than dropped.
    /// </remarks>
    public static JsonObject EnsureSlots(JsonObject group, SlotGroupKind kind)
    {
        ArgumentNullException.ThrowIfNull(group);

        int count = SlotCountFor(kind);
        if (group["slots"] is not JsonArray slots)
        {
            if (group.ContainsKey("slots"))
                throw new ClassicFilterException("Slot group 'slots' is not an array.");
            slots = new JsonArray();
            group["slots"] = slots;
        }

        var existing = new Dictionary<int, JsonObject>();
        var extras = new List<JsonNode?>();
        foreach (JsonNode? node in slots)
        {
            if (node is JsonObject slot &&
                slot.TryGetPropertyValue("id", out JsonNode? idNode) &&
                TryReadInteger(idNode, out int id) &&
                id >= 0 && id < count &&
                !existing.ContainsKey(id))
            {
                existing[id] = slot;
            }
            else
            {
                extras.Add(node);
            }
        }

        slots.Clear();
        for (int id = 0; id < count; id++)
            slots.Add(existing.TryGetValue(id, out JsonObject? slot) ? slot : CreateEmptySlot(id));
        foreach (JsonNode? extra in extras)
            slots.Add(extra);

        return group;
    }

    private static JsonObject CreateEmptySlot(int id) => new()
    {
        ["filterStack"] = new JsonObject
        {
            ["filters"] = new JsonArray(),
            ["selectedFilterCount"] = 0,
            ["upButtonDisabled"] = true,
            ["downButtonDisabled"] = true,
        },
        ["id"] = id,
        ["altText"] = id == 0 ? "settings.None" : id.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Slot objects in document order (non-object entries ignored).</summary>
    public static IReadOnlyList<JsonObject> GetSlots(JsonObject group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group["slots"] is JsonArray slots ? [.. slots.OfType<JsonObject>()] : [];
    }

    /// <summary>Gets a slot by its numeric id, or null.</summary>
    public static JsonObject? GetSlot(JsonObject group, int slotId)
    {
        ArgumentNullException.ThrowIfNull(group);
        return GetSlots(group).FirstOrDefault(slot =>
            slot.TryGetPropertyValue("id", out JsonNode? node) &&
            TryReadInteger(node, out int id) &&
            id == slotId);
    }

    /// <summary>Gets a slot's numeric id.</summary>
    /// <exception cref="ClassicFilterException">The slot has no integer id.</exception>
    public static int GetSlotId(JsonObject slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (slot.TryGetPropertyValue("id", out JsonNode? node) && TryReadInteger(node, out int id))
            return id;
        throw new ClassicFilterException("Slot has no integer 'id'.");
    }

    /// <summary>
    /// The selected slot id from <c>lastSlotIdx</c> (0 = None when the field is
    /// absent). This is selection state, not a slot count.
    /// </summary>
    public static int GetSelectedSlotId(JsonObject group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!group.TryGetPropertyValue("lastSlotIdx", out JsonNode? node) || node is null)
            return 0;
        if (TryReadInteger(node, out int id))
            return id;
        throw new ClassicFilterException("lastSlotIdx is not an integer.");
    }

    /// <summary>
    /// The selected slot object, or null when <c>lastSlotIdx</c> is 0 (None) or
    /// the slot is absent.
    /// </summary>
    public static JsonObject? GetSelectedSlot(JsonObject group)
    {
        int id = GetSelectedSlotId(group);
        return id == 0 ? null : GetSlot(group, id);
    }

    /// <summary>
    /// Sets <c>lastSlotIdx</c>, the overlay's selected slot (0 = None).
    /// </summary>
    /// <remarks>
    /// Game-filter slots accept 0–3. Ansel keeps a fixed slot count of 2 and
    /// the overlay's <c>applySlot</c> only stores selection for
    /// <c>modsSlotsInfo</c> (its default and pinned Ansel value is 1), so for
    /// <see cref="SlotGroupKind.Ansel"/> only slot 1 is accepted.
    /// </remarks>
    /// <exception cref="ClassicFilterException">Slot id outside the allowed range.</exception>
    public static void SetSelectedSlot(JsonObject group, int slotId, SlotGroupKind kind = SlotGroupKind.GameFilters)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (kind == SlotGroupKind.Ansel)
        {
            if (slotId != 1)
                throw new ClassicFilterException(
                    "Ansel pins lastSlotIdx to 1 (slot 0 is None and the overlay only stores free slot selection for game-filter slots).");
            group["lastSlotIdx"] = 1;
            return;
        }

        int count = SlotCountFor(kind);
        if (slotId < 0 || slotId >= count)
            throw new ClassicFilterException(
                $"Slot id {slotId} is outside 0..{count - 1} (slot 0 is None, numbered slots are 1..{count - 1}).");
        group["lastSlotIdx"] = slotId;
    }

    private static void RequireEditableSlot(JsonObject slot)
    {
        if (slot.TryGetPropertyValue("id", out JsonNode? node) &&
            TryReadInteger(node, out int id) &&
            id > 0)
        {
            return;
        }

        throw new ClassicFilterException(
            "Only numbered slots (id 1 or higher) can hold filters; slot 0 is the overlay's None slot.");
    }

    // ------------------------------------------------------------------
    // Stack operations
    // ------------------------------------------------------------------

    /// <summary>Filters in a slot, ordered by <c>stackIdx</c> low to high (ties keep array order).</summary>
    public static IReadOnlyList<JsonObject> GetFilters(JsonObject slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (slot["filterStack"] is not JsonObject stack || stack["filters"] is not JsonArray filters)
            return [];
        return [.. filters.OfType<JsonObject>().OrderBy(StackIndex)];
    }

    /// <summary>Gets a filter in a slot by shader basename or full <c>.fx</c> path, or null.</summary>
    public static JsonObject? FindFilter(JsonObject slot, string shaderOrPath)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (string.IsNullOrWhiteSpace(shaderOrPath))
            return null;

        string shader = ShaderNameOf(shaderOrPath);
        return GetFilters(slot)
            .FirstOrDefault(filter => string.Equals(ShaderOf(filter), shader, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Adds a catalog filter to the end of a slot's stack, authoring a complete
    /// entry (id, English name, controls with real bounds and defaults,
    /// stack/bookkeeping flags) stamped with the DriverStore <c>.fx</c> path.
    /// </summary>
    /// <param name="slot">Target slot object (must have a numeric id &gt;= 1).</param>
    /// <param name="shader">
    /// One of the 18 catalog shaders, by basename or full path.
    /// </param>
    /// <param name="basePath">
    /// Optional DriverStore template: either the NvCamera directory or the full
    /// <c>.fx</c> path of a filter already in the store (its directory is
    /// reused, never a newly probed one). When null, the directory is taken
    /// from the first rooted filter id in <paramref name="slot"/>, then from
    /// <paramref name="document"/>.
    /// </param>
    /// <param name="document">Optional root preset document used as a fallback template source.</param>
    /// <returns>The new filter node, now part of the slot.</returns>
    /// <exception cref="ClassicFilterException">
    /// Unknown shader, slot 0, duplicate filter type, stack cap reached, or no
    /// template path available.
    /// </exception>
    public static JsonObject AddFilter(JsonObject slot, string shader, string? basePath = null, JsonObject? document = null)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shader);
        RequireEditableSlot(slot);

        var definition = ClassicFilterCatalog.Get(shader);
        var existing = GetFilters(slot);

        if (existing.Any(filter => string.Equals(ShaderOf(filter), definition.Shader, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ClassicFilterException(
                $"{definition.Shader} is already in this slot; the overlay allows only one instance of each filter type.");
        }

        if (existing.Count >= ClassicFilterCatalog.MaxFiltersPerStack)
        {
            throw new ClassicFilterException(
                $"This slot already holds {existing.Count} filters; the stack cap is {ClassicFilterCatalog.MaxFiltersPerStack}.");
        }

        string id;
        if (!string.IsNullOrWhiteSpace(basePath))
        {
            id = BuildFilterId(definition.Shader, basePath);
        }
        else
        {
            string? directory = FindShaderDirectoryInSlot(slot)
                ?? (document is null ? null : FindShaderDirectory(document));
            if (directory is null)
            {
                throw new ClassicFilterException(
                    $"No DriverStore template path is available for {definition.Shader}; supply the existing NvCamera directory or a template .fx path, or add to a document that already holds a filter.");
            }

            id = BuildFilterId(definition.Shader, directory);
        }

        var entry = CreateFilterNode(definition, id);
        entry["stackIdx"] = existing.Count == 0 ? 0 : existing.Max(StackIndex) + 1;

        GetOrCreateFiltersArray(GetOrCreateStack(slot)).Add(entry);
        NormalizeStack(slot);
        return entry;
    }

    /// <summary>Removes a filter by shader basename (or full path) and renumbers the stack.</summary>
    /// <returns>The removed filter node (detached from the slot).</returns>
    /// <exception cref="ClassicFilterException">Slot not editable, or filter not present.</exception>
    public static JsonObject RemoveFilter(JsonObject slot, string shaderOrPath)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);
        RequireEditableSlot(slot);

        string shader = ShaderNameOf(shaderOrPath);
        JsonArray filters = GetOrCreateFiltersArray(GetOrCreateStack(slot));
        JsonObject? target = filters.OfType<JsonObject>()
            .FirstOrDefault(filter => string.Equals(ShaderOf(filter), shader, StringComparison.OrdinalIgnoreCase));

        if (target is null)
            throw new ClassicFilterException($"{shader} is not in this slot.");

        filters.Remove(target);
        NormalizeStack(slot);
        return target;
    }

    /// <summary>Removes every filter from a slot, keeping the slot and its unknown fields.</summary>
    public static void ClearSlot(JsonObject slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        RequireEditableSlot(slot);

        JsonArray filters = GetOrCreateFiltersArray(GetOrCreateStack(slot));
        foreach (JsonObject filter in filters.OfType<JsonObject>().ToList())
            filters.Remove(filter);
        NormalizeStack(slot);
    }

    /// <summary>
    /// Moves a filter to <paramref name="toIndex"/> in stack order (0 = applied
    /// first) and stamps <c>stackIdx</c> contiguously from 0.
    /// </summary>
    /// <exception cref="ClassicFilterException">
    /// Slot not editable, filter absent, or target index outside 0..count-1.
    /// </exception>
    public static void MoveFilter(JsonObject slot, string shaderOrPath, int toIndex)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);
        RequireEditableSlot(slot);

        var ordered = GetFilters(slot).ToList();
        string shader = ShaderNameOf(shaderOrPath);
        int from = ordered.FindIndex(filter => string.Equals(ShaderOf(filter), shader, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
            throw new ClassicFilterException($"{shader} is not in this slot.");
        if (toIndex < 0 || toIndex >= ordered.Count)
            throw new ClassicFilterException($"Target stack position {toIndex} is outside 0..{ordered.Count - 1}.");

        if (from != toIndex)
        {
            JsonObject moving = ordered[from];
            ordered.RemoveAt(from);
            ordered.Insert(toIndex, moving);
        }

        for (int i = 0; i < ordered.Count; i++)
            ordered[i]["stackIdx"] = i;

        NormalizeStack(slot);
    }

    /// <summary>
    /// Renumbers filters by <c>stackIdx</c> contiguously from 0, rewrites the
    /// <c>filters</c> array into stack order, and refreshes the stack
    /// bookkeeping (<c>selectedFilterCount</c>, <c>upButtonDisabled</c>,
    /// <c>downButtonDisabled</c>). Unknown fields on the stack and filters are
    /// preserved; unexpected non-object array entries are kept at the end.
    /// </summary>
    public static void NormalizeStack(JsonObject slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        JsonObject stack = GetOrCreateStack(slot);
        JsonArray filters = GetOrCreateFiltersArray(stack);

        var objects = new List<JsonObject>();
        var others = new List<JsonNode?>();
        foreach (JsonNode? node in filters)
        {
            if (node is JsonObject filter)
                objects.Add(filter);
            else
                others.Add(node);
        }

        var ordered = objects.OrderBy(StackIndex).ToList();
        for (int i = 0; i < ordered.Count; i++)
            ordered[i]["stackIdx"] = i;

        filters.Clear();
        foreach (JsonObject filter in ordered)
            filters.Add(filter);
        foreach (JsonNode? other in others)
            filters.Add(other);

        stack["selectedFilterCount"] = ordered.Count(IsSelected);
        bool disabled = ordered.Count <= 1;
        stack["upButtonDisabled"] = disabled;
        stack["downButtonDisabled"] = disabled;
    }

    private static JsonObject GetOrCreateStack(JsonObject slot)
    {
        if (slot["filterStack"] is JsonObject stack)
            return stack;
        if (slot.TryGetPropertyValue("filterStack", out JsonNode? existing) && existing is not null)
            throw new ClassicFilterException("slot.filterStack is not an object.");

        var created = new JsonObject { ["filters"] = new JsonArray() };
        slot["filterStack"] = created;
        return created;
    }

    private static JsonArray GetOrCreateFiltersArray(JsonObject stack)
    {
        if (stack["filters"] is JsonArray filters)
            return filters;
        if (stack.TryGetPropertyValue("filters", out JsonNode? existing) && existing is not null)
            throw new ClassicFilterException("filterStack.filters is not an array.");

        filters = new JsonArray();
        stack["filters"] = filters;
        return filters;
    }

    private static bool IsSelected(JsonObject filter) =>
        filter["isSelected"] is JsonValue value && value.TryGetValue(out bool selected) && selected;

    private static int StackIndex(JsonObject filter) =>
        filter.TryGetPropertyValue("stackIdx", out JsonNode? node) && TryReadInteger(node, out int index) ? index : 0;

    // ------------------------------------------------------------------
    // Authoring and path templates
    // ------------------------------------------------------------------

    /// <summary>
    /// Builds a complete, detached filter entry from the catalog with every
    /// control at its catalog default and <c>stackIdx</c> 0.
    /// </summary>
    /// <param name="definition">Catalog filter definition.</param>
    /// <param name="filterId">Full DriverStore path, e.g. <c>…\NvCamera\Details.fx</c>.</param>
    public static JsonObject CreateFilterNode(ClassicFilterDefinition definition, string filterId)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(filterId);

        var controls = new JsonArray();
        foreach (ClassicFilterControl control in definition.Controls)
            controls.Add(CreateControlNode(control));

        return new JsonObject
        {
            ["id"] = filterId,
            ["name"] = definition.DisplayName,
            ["isSelected"] = true,
            ["stackIdx"] = 0,
            ["controls"] = controls,
            ["isPPEFilter"] = false,
            ["isExpanded"] = false,
            ["errorCodes"] = new JsonArray(),
            ["isVisible"] = false,
        };
    }

    /// <summary>
    /// Builds a complete control node from catalog metadata, matching the
    /// store's observed shape (sliders carry bounds/step/current/default;
    /// booleans carry only their boolean value and array, never numeric fields).
    /// </summary>
    public static JsonObject CreateControlNode(ClassicFilterControl control)
    {
        ArgumentNullException.ThrowIfNull(control);

        if (control.IsBoolean)
        {
            bool initial = control.InitialBoolValue ?? false;
            return new JsonObject
            {
                ["controlType"] = FilterControlType.Boolean.ToStoreString(),
                ["displayName"] = control.DisplayName,
                ["currentValueArray"] = new JsonArray(JsonValue.Create(initial)),
                ["id"] = control.Id,
                ["dataType"] = FilterDataType.Bool.ToStoreString(),
                ["dimension"] = control.Dimension,
                ["currentValue"] = initial,
            };
        }

        double rawMin = RequireCatalogValue(control.MinValue, control, "minValue");
        double rawMax = RequireCatalogValue(control.MaxValue, control, "maxValue");
        double rawStep = RequireCatalogValue(control.StepSize, control, "stepSize");
        double uiMin = RequireCatalogValue(control.UiMinValue, control, "uiMinValue");
        double uiMax = RequireCatalogValue(control.UiMaxValue, control, "uiMaxValue");
        double uiStep = RequireCatalogValue(control.UiStepSize, control, "uiStepSize");
        double uiDefault = RequireCatalogValue(control.DefaultValue, control, "defaultValue");

        double rawDefault = UiToRaw(uiDefault, uiMin, uiMax, rawMin, rawMax);

        return new JsonObject
        {
            ["controlType"] = control.ControlType.ToStoreString(),
            ["displayName"] = control.DisplayName,
            ["currentValueArray"] = new JsonArray(JsonValue.Create(rawDefault)),
            ["id"] = control.Id,
            ["dataType"] = control.DataType.ToStoreString(),
            ["dimension"] = control.Dimension,
            ["measureUnit"] = control.MeasureUnit,
            ["minValue"] = rawMin,
            ["maxValue"] = rawMax,
            ["stepSize"] = rawStep,
            ["currentValue"] = rawDefault,
            ["uiMinValue"] = uiMin,
            ["uiMaxValue"] = uiMax,
            ["uiStepSize"] = uiStep,
            ["currentUIValue"] = uiDefault,
            ["defaultValue"] = uiDefault,
        };
    }

    private static double RequireCatalogValue(double? value, ClassicFilterControl control, string field) =>
        value ?? throw new ClassicFilterException(
            $"Catalog metadata for {control.DisplayName} lacks {field}.");

    /// <summary>
    /// The directory this slot's filters are loaded from (first rooted
    /// <c>id</c>), or null. The id is a logical identifier carrying the
    /// local DriverStore hash; keeping the one the store already uses is the
    /// correct default.
    /// </summary>
    public static string? FindShaderDirectoryInSlot(JsonObject slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        foreach (JsonObject filter in GetFilters(slot))
        {
            if (TryGetShaderDirectory(filter, out string? directory))
                return directory;
        }

        return null;
    }

    /// <summary>
    /// The DriverStore NvCamera directory used by any filter in the document
    /// (first rooted <c>id</c>, scanning game filters then Ansel in document
    /// order), or null when no filter carries a rooted id.
    /// </summary>
    public static string? FindShaderDirectory(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);

        foreach ((string _, JsonNode? gameNode) in Presets(document))
        {
            if (gameNode is not JsonObject game)
                continue;

            foreach (string property in new[] { GameFiltersProperty, AnselProperty })
            {
                if (game[property] is not JsonObject group || group["slots"] is not JsonArray slots)
                    continue;

                foreach (JsonObject slot in slots.OfType<JsonObject>())
                {
                    string? directory = FindShaderDirectoryInSlot(slot);
                    if (directory is not null)
                        return directory;
                }
            }
        }

        return null;
    }

    private static bool TryGetShaderDirectory(JsonObject filter, out string? directory)
    {
        directory = null;
        string id = FilterId(filter);
        if (id.Length == 0 || !Path.IsPathRooted(id))
            return false;

        string? parent = Path.GetDirectoryName(id);
        if (string.IsNullOrEmpty(parent))
            return false;

        directory = parent;
        return true;
    }

    private static string BuildFilterId(string shader, string basePath)
    {
        string trimmed = basePath.Trim();
        string? directory = trimmed.EndsWith(".fx", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(trimmed)
            : trimmed;

        if (string.IsNullOrWhiteSpace(directory))
            throw new ClassicFilterException($"Base path '{basePath}' has no directory component.");

        return Path.Combine(directory, shader);
    }

    private static string FilterId(JsonObject filter) =>
        filter["id"] is JsonValue value && value.TryGetValue(out string? id) ? id ?? string.Empty : string.Empty;

    private static string ShaderOf(JsonObject filter) => ShaderNameOf(FilterId(filter));

    /// <summary>Shader basename of a filter id or shader name (e.g. <c>Details.fx</c>).</summary>
    public static string ShaderNameOf(string shaderOrPath) => Path.GetFileName(shaderOrPath.Trim());

    // ------------------------------------------------------------------
    // Controls
    // ------------------------------------------------------------------

    /// <summary>
    /// Gets a control node by (shader basename, control id), or null when the
    /// filter or control is not in the slot.
    /// </summary>
    public static JsonObject? FindControl(JsonObject slot, string shaderOrPath, int controlId)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);

        JsonObject? filter = FindFilter(slot, shaderOrPath);
        if (filter is null || filter["controls"] is not JsonArray controls)
            return null;

        return controls.OfType<JsonObject>().FirstOrDefault(control =>
            control.TryGetPropertyValue("id", out JsonNode? node) &&
            TryReadInteger(node, out int id) &&
            id == controlId);
    }

    /// <summary>
    /// True when the control is an on/off toggle: <c>controlType</c> is
    /// <c>boolean</c> or <c>dataType</c> is <c>bool</c> (case-insensitive).
    /// </summary>
    public static bool IsBooleanControl(JsonObject control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return IsStoreText(control, "controlType", "boolean") || IsStoreText(control, "dataType", "bool");
    }

    private static bool IsStoreText(JsonObject node, string property, string expected) =>
        node[property] is JsonValue value &&
        value.TryGetValue(out string? text) &&
        string.Equals(text, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a boolean control's <c>currentValue</c> (false when not a JSON true).</summary>
    /// <exception cref="ClassicFilterException">The control is not a boolean.</exception>
    public static bool GetBooleanValue(JsonObject control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!IsBooleanControl(control))
            throw new ClassicFilterException("Control is not a boolean.");

        return control["currentValue"] is JsonValue value && value.TryGetValue(out bool flag) && flag;
    }

    /// <summary>Reads a slider's displayed value (<c>currentUIValue</c>).</summary>
    /// <exception cref="ClassicFilterException">The control is a boolean or lacks a finite <c>currentUIValue</c>.</exception>
    public static double GetSliderUiValue(JsonObject control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (IsBooleanControl(control))
            throw new ClassicFilterException("Control is a boolean, not a slider.");

        return RequireNumber(control, "currentUIValue");
    }

    /// <summary>
    /// Reads a slider's recorded default (<c>defaultValue</c>, UI units), or
    /// null on booleans and when no finite default is recorded.
    /// </summary>
    public static double? GetDefaultUiValue(JsonObject control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (IsBooleanControl(control))
            return null;
        return TryReadNumber(control["defaultValue"], out double value) ? value : null;
    }

    /// <summary>
    /// Clamps <paramref name="uiValue"/> to the slider's range and snaps it
    /// onto the overlay's grid <c>uiMin + k * uiStep</c>, whose reachable
    /// maximum is the last grid point at or below <paramref name="uiMax"/>.
    /// A non-positive or non-finite step means "no grid": the value is only
    /// clamped (mirrors NvFilterStudio's <c>ControlEntry.SnapToStep</c>).
    /// </summary>
    public static double SnapSliderValue(double uiValue, double uiMin, double uiMax, double uiStep)
    {
        if (!double.IsFinite(uiValue) || !double.IsFinite(uiMin) || !double.IsFinite(uiMax))
            throw new ClassicFilterException("Slider value and UI bounds must be finite numbers.");
        if (!(uiMax > uiMin))
            throw new ClassicFilterException("Slider uiMaxValue must exceed uiMinValue.");

        double clamped = Math.Clamp(uiValue, uiMin, uiMax);
        if (!double.IsFinite(uiStep) || uiStep <= 0)
            return clamped;

        double snapped = uiMin + (Math.Round((clamped - uiMin) / uiStep) * uiStep);
        if (snapped > uiMax)
            snapped -= uiStep;
        if (snapped < uiMin)
            snapped = uiMin;
        return snapped;
    }

    /// <summary>
    /// Maps a UI value to the normalised raw value the shader receives:
    /// <c>(max - min) * (ui - uiMin) / (uiMax - uiMin) + min</c>.
    /// </summary>
    public static double UiToRaw(double uiValue, double uiMin, double uiMax, double rawMin, double rawMax)
    {
        RequireFinite(uiValue, nameof(uiValue));
        RequireFinite(uiMin, nameof(uiMin));
        RequireFinite(uiMax, nameof(uiMax));
        RequireFinite(rawMin, nameof(rawMin));
        RequireFinite(rawMax, nameof(rawMax));

        if (!(uiMax > uiMin))
            throw new ClassicFilterException("uiMaxValue must exceed uiMinValue.");
        if (!(rawMax > rawMin))
            throw new ClassicFilterException("maxValue must exceed minValue.");

        return (rawMax - rawMin) * (uiValue - uiMin) / (uiMax - uiMin) + rawMin;
    }

    /// <summary>Inverse of <see cref="UiToRaw"/>: maps a raw value back to UI units.</summary>
    public static double RawToUi(double rawValue, double rawMin, double rawMax, double uiMin, double uiMax) =>
        UiToRaw(rawValue, rawMin, rawMax, uiMin, uiMax);

    /// <summary>
    /// Sets a slider control by (shader basename, control id) from a UI value.
    /// The value is snapped onto the control's grid and written as
    /// <c>currentUIValue</c>, <c>currentValue</c> and
    /// <c>currentValueArray[dimension]</c>.
    /// </summary>
    /// <returns>The snapped UI value that was written.</returns>
    /// <exception cref="ClassicFilterException">
    /// Filter/control absent, control is a boolean, value is non-finite or
    /// outside [uiMinValue, uiMaxValue], or the stored slider metadata is
    /// missing/invalid.
    /// </exception>
    public static double SetSliderValue(JsonObject slot, string shaderOrPath, int controlId, double uiValue)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);

        JsonObject control = RequireControl(slot, shaderOrPath, controlId);
        if (IsBooleanControl(control))
        {
            throw new ClassicFilterException(
                $"{ShaderNameOf(shaderOrPath)} control {controlId} is a boolean; use SetBooleanValue instead.");
        }

        if (!double.IsFinite(uiValue))
            throw new ClassicFilterException("Slider value must be a finite number.");

        SliderBounds bounds = ReadSliderBounds(control);
        if (uiValue < bounds.UiMin || uiValue > bounds.UiMax)
        {
            throw new ClassicFilterException(
                $"UI value {uiValue.ToString("R", CultureInfo.InvariantCulture)} is outside " +
                $"{bounds.UiMin.ToString("R", CultureInfo.InvariantCulture)}..{bounds.UiMax.ToString("R", CultureInfo.InvariantCulture)} " +
                $"for {ShaderNameOf(shaderOrPath)} control {controlId}.");
        }

        return WriteSlider(control, bounds, uiValue);
    }

    /// <summary>
    /// Sets a boolean control by (shader basename, control id). Only
    /// <c>currentValue</c> is written as a JSON boolean, with
    /// <c>currentValueArray[dimension]</c> updated when that array exists;
    /// no numeric field is ever added or touched.
    /// </summary>
    /// <exception cref="ClassicFilterException">Filter/control absent or the control is a slider.</exception>
    public static void SetBooleanValue(JsonObject slot, string shaderOrPath, int controlId, bool value)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);

        JsonObject control = RequireControl(slot, shaderOrPath, controlId);
        if (!IsBooleanControl(control))
        {
            throw new ClassicFilterException(
                $"{ShaderNameOf(shaderOrPath)} control {controlId} is a slider; use SetSliderValue instead.");
        }

        control["currentValue"] = value;
        WriteCurrentValueArray(control, JsonValue.Create(value), createIfMissing: false);
    }

    /// <summary>Flips a boolean control and returns its new state.</summary>
    public static bool ToggleBoolean(JsonObject slot, string shaderOrPath, int controlId)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);

        JsonObject control = RequireControl(slot, shaderOrPath, controlId);
        if (!IsBooleanControl(control))
            throw new ClassicFilterException($"{ShaderNameOf(shaderOrPath)} control {controlId} is not a boolean.");

        bool next = !GetBooleanValue(control);
        control["currentValue"] = next;
        WriteCurrentValueArray(control, JsonValue.Create(next), createIfMissing: false);
        return next;
    }

    /// <summary>
    /// Resets a control to its recorded default. Numeric controls are set to
    /// <c>defaultValue</c> through the normal snap/mapping path; if no finite
    /// default is recorded, or the control is a boolean (the store records no
    /// default for booleans), nothing changes and
    /// <see cref="ControlResetResult.NoRecordedDefault"/> is returned.
    /// </summary>
    public static ControlResetResult ResetControl(JsonObject slot, string shaderOrPath, int controlId)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderOrPath);

        JsonObject control = RequireControl(slot, shaderOrPath, controlId);
        if (IsBooleanControl(control))
            return ControlResetResult.NoRecordedDefault;
        if (!TryReadNumber(control["defaultValue"], out double defaultValue))
            return ControlResetResult.NoRecordedDefault;

        SliderBounds bounds = ReadSliderBounds(control);
        WriteSlider(control, bounds, defaultValue);
        return ControlResetResult.Reset;
    }

    private static double WriteSlider(JsonObject control, SliderBounds bounds, double requestedUi)
    {
        double snapped = SnapSliderValue(requestedUi, bounds.UiMin, bounds.UiMax, bounds.UiStep);
        double raw = UiToRaw(snapped, bounds.UiMin, bounds.UiMax, bounds.RawMin, bounds.RawMax);

        control["currentUIValue"] = snapped;
        control["currentValue"] = raw;
        WriteCurrentValueArray(control, JsonValue.Create(raw), createIfMissing: true);
        return snapped;
    }

    private static JsonObject RequireControl(JsonObject slot, string shaderOrPath, int controlId)
    {
        string shader = ShaderNameOf(shaderOrPath);
        JsonObject? filter = FindFilter(slot, shader);
        if (filter is null)
            throw new ClassicFilterException($"{shader} is not in this slot.");

        if (filter["controls"] is JsonArray controls)
        {
            foreach (JsonObject control in controls.OfType<JsonObject>())
            {
                if (control.TryGetPropertyValue("id", out JsonNode? node) &&
                    TryReadInteger(node, out int id) &&
                    id == controlId)
                {
                    return control;
                }
            }
        }

        throw new ClassicFilterException($"{shader} has no control with id {controlId}.");
    }

    private readonly record struct SliderBounds(double RawMin, double RawMax, double UiMin, double UiMax, double UiStep);

    private static SliderBounds ReadSliderBounds(JsonObject control)
    {
        double rawMin = RequireNumber(control, "minValue");
        double rawMax = RequireNumber(control, "maxValue");
        double uiMin = RequireNumber(control, "uiMinValue");
        double uiMax = RequireNumber(control, "uiMaxValue");
        double uiStep = RequireNumber(control, "uiStepSize");

        if (!(rawMax > rawMin))
            throw new ClassicFilterException($"Control {DescribeControl(control)} has maxValue <= minValue; refusing to map values.");
        if (!(uiMax > uiMin))
            throw new ClassicFilterException($"Control {DescribeControl(control)} has uiMaxValue <= uiMinValue; refusing to map values.");
        if (!(uiStep > 0))
            throw new ClassicFilterException($"Control {DescribeControl(control)} has a non-positive uiStepSize; refusing to snap to an invalid grid.");

        return new SliderBounds(rawMin, rawMax, uiMin, uiMax, uiStep);
    }

    private static void WriteCurrentValueArray(JsonObject control, JsonNode value, bool createIfMissing)
    {
        int dimension = ReadDimension(control);

        if (control.TryGetPropertyValue("currentValueArray", out JsonNode? existing))
        {
            if (existing is not JsonArray array)
                throw new ClassicFilterException($"Control {DescribeControl(control)} has a non-array currentValueArray.");

            if (dimension < array.Count)
                array[dimension] = value;
            else if (dimension == array.Count)
                array.Add(value);
            else
                throw new ClassicFilterException(
                    $"Control {DescribeControl(control)} has dimension {dimension} beyond its currentValueArray length {array.Count}.");
            return;
        }

        if (!createIfMissing)
            return;

        if (dimension != 0)
            throw new ClassicFilterException($"Control {DescribeControl(control)} lacks currentValueArray for dimension {dimension}.");

        control["currentValueArray"] = new JsonArray(value);
    }

    private static int ReadDimension(JsonObject control)
    {
        if (!control.TryGetPropertyValue("dimension", out JsonNode? node) || node is null)
            return 0;
        if (TryReadInteger(node, out int dimension) && dimension >= 0)
            return dimension;
        throw new ClassicFilterException($"Control {DescribeControl(control)} has an invalid dimension.");
    }

    private static double RequireNumber(JsonObject control, string field)
    {
        if (!TryReadNumber(control[field], out double value))
        {
            throw new ClassicFilterException(
                $"Control {DescribeControl(control)} lacks a finite numeric '{field}' in the stored metadata; refusing to guess it.");
        }

        return value;
    }

    private static string DescribeControl(JsonObject control)
    {
        string name = control["displayName"] is JsonValue value &&
                      value.TryGetValue(out string? text) &&
                      !string.IsNullOrEmpty(text)
            ? text
            : "?";
        return control.TryGetPropertyValue("id", out JsonNode? node) && TryReadInteger(node, out int id)
            ? $"'{name}' (id {id})"
            : $"'{name}'";
    }

    private static void RequireFinite(double value, string name)
    {
        if (!double.IsFinite(value))
            throw new ClassicFilterException($"{name} must be a finite number.");
    }

    private static bool TryReadNumber(JsonNode? node, out double number)
    {
        if (node is JsonValue value && value.TryGetValue(out double parsed) && double.IsFinite(parsed))
        {
            number = parsed;
            return true;
        }

        number = 0;
        return false;
    }

    private static bool TryReadInteger(JsonNode? node, out int value)
    {
        value = 0;
        if (node is not JsonValue json)
            return false;

        if (json.TryGetValue(out int integer))
        {
            value = integer;
            return true;
        }

        if (json.TryGetValue(out double number) &&
            double.IsFinite(number) &&
            number >= int.MinValue &&
            number <= int.MaxValue &&
            Math.Floor(number) == number)
        {
            value = (int)number;
            return true;
        }

        return false;
    }
}
