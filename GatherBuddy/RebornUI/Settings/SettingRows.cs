using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.Localization;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.RebornUI.Settings;

internal static class SettingRows
{
    public delegate bool RowDraw<T>(string label, string? description, bool enabled, ref T value);

    public delegate bool RowDraw<T, TState>(ConfigSetting<T> setting, TState state, string label, string? description, bool enabled, ref T value);

    internal static readonly M3Segment[] AboveBelowSegments =
    [
        new(Loc.N("Above"), FontAwesomeIcon.ArrowUp),
        new(Loc.N("Below"), FontAwesomeIcon.ArrowDown),
    ];

    private static readonly string[] ModifierLabels = Array.ConvertAll(ModifierHotkey.ValidModifiers, m => m.Modifier == VirtualKey.NO_KEY ? Loc.N("None") : m.ToString());

    private static readonly Dictionary<ConfigSetting, M3PluginRequirement[]> PluginCache = [];

    private static float GutterSize
        => 22f * M3.Scale;

    private static float GutterWidth
        => GutterSize + M3.Space1;

    public static M3PluginRequirement[] Plugins(ConfigSetting setting)
    {
        if (!PluginCache.TryGetValue(setting, out var plugins))
        {
            plugins = new M3PluginRequirement[setting.Plugins.Count];
            for (var i = 0; i < plugins.Length; ++i)
            {
                plugins[i] = new M3PluginRequirement(setting.Plugins[i].InternalName, setting.Plugins[i].DisplayName);
            }

            PluginCache[setting] = plugins;
        }

        return plugins;
    }

    public static string SearchText(ConfigSetting setting)
    {
        var text = $"{setting.Label} {setting.Description} {setting.Display?.Keywords}";
        foreach (var plugin in setting.Plugins)
        {
            text += $" {plugin.InternalName} {plugin.DisplayName}";
        }

        return text;
    }

    public static bool Row<T>(ConfigSetting<T> setting, RowDraw<T> draw, string? label = null, string? description = null, bool enabled = true)
        => Row(setting, draw, static (ConfigSetting<T> _, RowDraw<T> inner, string l, string? d, bool e, ref T v) => inner(l, d, e, ref v), label,
            description, enabled);

    public static bool Row<T, TState>(ConfigSetting<T> setting, TState state, RowDraw<T, TState> draw, string? label = null, string? description = null,
        bool enabled = true)
    {
        var store = GatherBuddy.ConfigStore;
        var config = store.Config;
        var rowLabel = label == null ? setting.RowLabel : $"{label}##{setting.Path}";

        if (setting.DependsOn is ConfigSetting<bool> dependency && !dependency.Get(config))
        {
            enabled = false;
            description = description == null ? setting.DisabledDescription : Join(description, Loc.F("Turn on '{0}' to change this.", dependency.Label));
        }
        else
        {
            description ??= setting.Description;
        }

        var owner = store.OverrideOwner(setting);
        if (owner != null)
        {
            description = Join(Loc.F("Set by {0} for now. Changing it here keeps your value.", owner), description);
        }

        var start = ImGui.GetCursorScreenPos();
        var gutter = GutterWidth;
        var value = setting.Get(config);
        var current = value;
        bool changed;
        ImGui.Indent(gutter);
        try
        {
            changed = draw(setting, state, rowLabel, description.Length == 0 ? null : description, enabled, ref value);
        }
        finally
        {
            ImGui.Unindent(gutter);
        }

        DrawGutter(store, setting, label ?? setting.Label, start, owner);
        if (!changed || EqualityComparer<T>.Default.Equals(value, current))
        {
            return false;
        }

        store.Set(setting, value);
        return true;
    }

    public static bool Switch(ConfigSetting<bool> setting, string? label = null, string? description = null)
        => Row(setting, 0, static (ConfigSetting<bool> _, int _, string l, string? d, bool e, ref bool v) => M3Widgets.RowSwitch(l, ref v, d, e), label,
            description);

    public static bool PluginSwitch(ConfigSetting<bool> setting, bool any = false, bool enabled = true, string? label = null, string? description = null)
        => Row(setting, any, static (ConfigSetting<bool> s, bool any, string l, string? d, bool e, ref bool v)
            => M3Widgets.RowPluginSwitch(l, ref v, Plugins(s), d, any, e), label, description, enabled);

    public static bool Number(ConfigSetting<int> setting)
        => Row(setting, 0, static (ConfigSetting<int> s, int _, string l, string? d, bool e, ref int v) =>
        {
            var (min, max, step, unit) = IntRange(s);
            return M3Widgets.RowNumber(l, ref v, step, min, max, unit, d, e);
        });

    public static bool Number(ConfigSetting<uint> setting)
        => Row(setting, 0, static (ConfigSetting<uint> s, int _, string l, string? d, bool e, ref uint v) =>
        {
            var (min, max, step, unit) = IntRange(s);
            var value = (int)Math.Min(v, int.MaxValue);
            if (!M3Widgets.RowNumber(l, ref value, step, min, max, unit, d, e))
            {
                return false;
            }

            v = (uint)Math.Max(0, value);
            return true;
        });

    public static bool Number(ConfigSetting<ushort> setting)
        => Row(setting, 0, static (ConfigSetting<ushort> s, int _, string l, string? d, bool e, ref ushort v) =>
        {
            var (min, max, step, unit) = IntRange(s);
            int value = v;
            if (!M3Widgets.RowNumber(l, ref value, step, min, max, unit, d, e))
            {
                return false;
            }

            v = (ushort)Math.Clamp(value, ushort.MinValue, ushort.MaxValue);
            return true;
        });

    public static bool Number(ConfigSetting<float> setting)
        => Row(setting, 0, static (ConfigSetting<float> s, int _, string l, string? d, bool e, ref float v) =>
        {
            var range = s.Range;
            return M3Widgets.RowNumber(l, ref v, (float)(range?.Step ?? 0), (float)(range?.Min ?? float.MinValue), (float)(range?.Max ?? float.MaxValue),
                range?.Format ?? "%.1f", Loc.TOrNull(range?.Unit), d, e);
        });

    public static bool Slider(ConfigSetting<int> setting)
        => Row(setting, 0, static (ConfigSetting<int> s, int _, string l, string? d, bool e, ref int v) =>
        {
            var (min, max, _, _) = IntRange(s);
            return M3Widgets.RowDragInt(l, ref v, min, max, d, enabled: e, step: (int)(s.Range?.Step ?? 0));
        });

    public static bool Slider(ConfigSetting<byte> setting)
        => Row(setting, 0, static (ConfigSetting<byte> s, int _, string l, string? d, bool e, ref byte v) =>
        {
            var (min, max, _, _) = IntRange(s);
            int value = v;
            if (!M3Widgets.RowDragInt(l, ref value, min, max, d, enabled: e, step: (int)(s.Range?.Step ?? 0)))
            {
                return false;
            }

            v = (byte)Math.Clamp(value, byte.MinValue, byte.MaxValue);
            return true;
        });

    public static bool Slider(ConfigSetting<float> setting, float factor = 1f, string? format = null, string? description = null, bool enabled = true)
        => Row(setting, (Factor: factor, Format: format), static (ConfigSetting<float> s, (float Factor, string? Format) state, string l, string? d, bool e,
            ref float v) =>
        {
            var range = s.Range;
            var shown = v * state.Factor;
            if (!M3Widgets.RowDragFloat(l, ref shown, (float)(range?.Min ?? 0) * state.Factor, (float)(range?.Max ?? 1) * state.Factor,
                    state.Format ?? range?.Format ?? "%.2f", d, enabled: e, step: (float)(range?.Step ?? 0) * state.Factor))
            {
                return false;
            }

            v = shown / state.Factor;
            return true;
        }, description: description, enabled: enabled);

    public static bool Combo<T>(ConfigSetting<T> setting, bool search = false) where T : struct, Enum
        => Row(setting, search, static (ConfigSetting<T> _, bool search, string l, string? d, bool e, ref T v)
            => M3Widgets.RowCombo(l, ref v, d, null, search, e));

    public static bool Choice<T>(ConfigSetting<T> setting, IReadOnlyList<T> values, IReadOnlyList<string> labels, bool search = false, bool enabled = true,
        string? description = null)
        => Row(setting, (Values: values, Labels: labels, Search: search), static (ConfigSetting<T> _,
            (IReadOnlyList<T> Values, IReadOnlyList<string> Labels, bool Search) state, string l, string? d, bool e, ref T v) =>
        {
            var index = Math.Max(0, IndexOf(state.Values, v));
            if (!M3Widgets.RowCombo(l, ref index, state.Labels, d, state.Search, e) || index < 0 || index >= state.Values.Count)
            {
                return false;
            }

            v = state.Values[index];
            return true;
        }, description: description, enabled: enabled);

    public static bool Segmented<T>(ConfigSetting<T> setting, IReadOnlyList<T> values, M3Segment[] segments, bool enabled = true, string? description = null)
        => Row(setting, (Values: values, Segments: segments), static (ConfigSetting<T> _, (IReadOnlyList<T> Values, M3Segment[] Segments) state, string l,
            string? d, bool e, ref T v) =>
        {
            var index = Math.Max(0, IndexOf(state.Values, v));
            if (!M3Widgets.RowSegmented(l, ref index, Loc.T(state.Segments), d, e) || index < 0 || index >= state.Values.Count)
            {
                return false;
            }

            v = state.Values[index];
            return true;
        }, description: description, enabled: enabled);

    public static bool Text(ConfigSetting<string> setting, string? hint = null, int maxLength = 256)
        => Row(setting, (Hint: hint, MaxLength: maxLength), static (ConfigSetting<string> _, (string? Hint, int MaxLength) state, string l, string? d, bool e,
            ref string v) => M3Widgets.RowText(l, ref v, state.Hint, d, state.MaxLength, e));

    public static bool FormatText(ConfigSetting<string> setting)
        => Row(setting, 0, static (ConfigSetting<string> s, int _, string label, string? description, bool _, ref string value) =>
        {
            var row = M3SettingRow.Begin(s.Label, description, Vector2.Zero);
            M3SettingRow.End(row);
            var width = MathF.Max(64f * M3.Scale, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            var start = ImGui.GetCursorScreenPos();
            var changed = M3TextField.Draw(s.FieldId, Loc.T("Leave empty for no chat message"), ref value, width);
            ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + M3TextField.Height));
            ImGui.Dummy(new Vector2(width, M3.Space2));
            return changed;
        });

    public static bool Hotkey(ConfigSetting<ModifiableHotkey> setting)
        => Row(setting, 0, static (ConfigSetting<ModifiableHotkey> _, int _, string l, string? d, bool e, ref ModifiableHotkey v) =>
        {
            var value = ToM3(v);
            if (!M3Widgets.RowHotkey(l, ref value, d, enabled: e))
            {
                return false;
            }

            var hotkey = FromM3(value);
            if (hotkey == v)
            {
                return false;
            }

            v = hotkey;
            return true;
        });

    public static bool HoldKey(ConfigSetting<VirtualKey> setting, VirtualKey[] allowed)
        => Row(setting, allowed, static (ConfigSetting<VirtualKey> _, VirtualKey[] allowed, string l, string? d, bool e, ref VirtualKey v) =>
        {
            var value = v == VirtualKey.NO_KEY ? M3Hotkey.None : new M3Hotkey(v);
            if (!M3Widgets.RowHotkey(l, ref value, d, modifiers: false, enabled: e, modifierKeys: true) || Array.IndexOf(allowed, value.Key) < 0)
            {
                return false;
            }

            v = value.Key;
            return true;
        });

    public static bool Modifier(ConfigSetting<ModifierHotkey> setting)
        => Row(setting, 0, static (ConfigSetting<ModifierHotkey> _, int _, string l, string? d, bool e, ref ModifierHotkey v) =>
        {
            var index = Math.Max(0, Array.IndexOf(ModifierHotkey.ValidModifiers, v));
            if (!M3Widgets.RowCombo(l, ref index, Loc.T(ModifierLabels), d, enabled: e) || index < 0 || index >= ModifierHotkey.ValidModifiers.Length)
            {
                return false;
            }

            v = ModifierHotkey.ValidModifiers[index];
            return true;
        });

    public static M3Hotkey ToM3(ModifiableHotkey hotkey)
    {
        if (hotkey.Hotkey == VirtualKey.NO_KEY)
        {
            return M3Hotkey.None;
        }

        bool Has(VirtualKey key)
            => hotkey.Modifier1.Modifier == key || hotkey.Modifier2.Modifier == key;

        return new M3Hotkey(hotkey.Hotkey, Has(VirtualKey.CONTROL), Has(VirtualKey.SHIFT), Has(VirtualKey.MENU));
    }

    public static ModifiableHotkey FromM3(M3Hotkey hotkey)
    {
        if (hotkey.IsEmpty)
        {
            return new ModifiableHotkey();
        }

        var modifiers = new List<ModifierHotkey>(3);
        if (hotkey.Ctrl)
        {
            modifiers.Add(ModifierHotkey.Control);
        }

        if (hotkey.Alt)
        {
            modifiers.Add(ModifierHotkey.Alt);
        }

        if (hotkey.Shift)
        {
            modifiers.Add(ModifierHotkey.Shift);
        }

        var result = new ModifiableHotkey(hotkey.Key);
        if (modifiers.Count > 0)
        {
            result.SetModifier1(modifiers[0]);
        }

        if (modifiers.Count > 1)
        {
            result.SetModifier2(modifiers[1]);
        }

        return result;
    }

    private static void DrawGutter(ConfigStore store, ConfigSetting setting, string label, Vector2 start, string? owner)
    {
        if (owner == null && !store.IsStored(setting))
        {
            return;
        }

        var end = ImGui.GetCursorScreenPos();
        var bottom = end.Y - ImGui.GetStyle().ItemSpacing.Y;
        var size = GutterSize;
        ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + MathF.Max(0f, (bottom - start.Y - size) * 0.5f)));
        if (owner != null)
        {
            M3Widgets.IconButton(setting.OverrideId, FontAwesomeIcon.Plug, Loc.F("Set by {0} for now. Changing it here keeps your value.", owner),
                tint: M3.Scheme.Tertiary, diameter: size);
        }
        else if (M3Widgets.IconButton(setting.ResetId, FontAwesomeIcon.Undo, setting.ResetTooltip, tint: M3.Scheme.Primary, diameter: size))
        {
            var previous = setting.GetBoxed(store.Config);
            store.Reset(setting);
            M3Snackbar.Show(Loc.F("Reset '{0}' to its default.", label), Loc.T("Undo"), () => store.Set(setting, previous));
        }

        ImGui.SetCursorScreenPos(end);
    }

    private static (int Min, int Max, int Step, string? Unit) IntRange(ConfigSetting setting)
    {
        var range = setting.Range;
        return ((int)(range?.Min ?? int.MinValue), (int)(range?.Max ?? int.MaxValue), Math.Max(1, (int)(range?.Step ?? 1)), Loc.TOrNull(range?.Unit));
    }

    private static int IndexOf<T>(IReadOnlyList<T> values, T value)
    {
        for (var i = 0; i < values.Count; ++i)
        {
            if (EqualityComparer<T>.Default.Equals(values[i], value))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Join(string? first, string? second)
        => string.IsNullOrEmpty(first) ? second ?? string.Empty
         : string.IsNullOrEmpty(second) ? first
         : $"{first} {second}";
}
