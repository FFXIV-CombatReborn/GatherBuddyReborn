using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace GatherBuddy.RebornUI;

internal static class Ui
{
    public static void ClippedDraw<T>(IReadOnlyList<T> items, Action<T> draw, float rowHeight)
    {
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(items.Count, rowHeight);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; ++i)
            {
                draw(items[i]);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    public static bool IconListRow(string id, uint iconId, string label, bool selected, float iconSize, string? trailing = null,
        Vector4? trailingColor = null)
    {
        var s = M3.Scheme;
        var height = iconSize + M3.Space2;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        var max = min + new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();
        if (selected)
        {
            drawList.AddRectFilled(min, max, M3.U32(s.SecondaryContainer), M3.ShapeSmall);
        }
        else if (hovered)
        {
            drawList.AddRectFilled(min, max, M3.U32(s.OnSurface, M3.StateHover), M3.ShapeSmall);
        }

        var iconMin = min + new Vector2(M3.Space1, (height - iconSize) * 0.5f);
        if (iconId > 0)
        {
            M3ActionIcon.Image(drawList, M3ActionIcon.GameIcon(iconId), iconMin, iconMin + new Vector2(iconSize), M3.ShapeExtraSmall);
        }

        var textY = min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f;
        var trailingSize = string.IsNullOrEmpty(trailing) ? 0f : ImGui.CalcTextSize(trailing).X;
        if (trailingSize > 0f)
        {
            drawList.AddText(new Vector2(max.X - M3.Space2 - trailingSize, textY), M3.TextU32(trailingColor ?? s.OnSurfaceVariant), trailing);
        }

        var textX = iconMin.X + iconSize + M3.Space2;
        var shown = M3Navigation.Truncate(label, MathF.Max(8f, max.X - textX - M3.Space2 - (trailingSize > 0f ? trailingSize + M3.Space2 : 0f)));
        drawList.AddText(new Vector2(textX, textY), M3.TextU32(selected ? s.OnSecondaryContainer : s.OnSurface), shown);
        return clicked;
    }

    public static bool IsDropping(string label)
        => !ImGui.AcceptDragDropPayload(label).IsNull;

    public static string ReadClipboard()
    {
        try
        {
            return ImGui.GetClipboardText() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static void TextShadowed(ImDrawListPtr drawList, Vector2 position, string text, uint color, uint shadowColor, int shadowWidth = 1)
    {
        for (var i = -shadowWidth; i <= shadowWidth; i++)
        {
            for (var j = -shadowWidth; j <= shadowWidth; j++)
            {
                if (i != 0 || j != 0)
                {
                    drawList.AddText(position + new Vector2(i, j), shadowColor, text);
                }
            }
        }

        drawList.AddText(position, color, text);
    }

    public readonly struct Row(float height)
    {
        private readonly float _top = ImGui.GetCursorScreenPos().Y;

        public void Place(float itemHeight)
            => ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, _top + (height - itemHeight) * 0.5f));

        public void Next(float itemHeight, float gap)
        {
            ImGui.SameLine(0, gap);
            Place(itemHeight);
        }

        public void NextText(string text, M3TextStyle style, float gap)
        {
            Next(height, gap);
            RowText(text, height, style);
        }
    }

    public static float LabeledCheckboxHeight
        => MathF.Max(M3Widgets.CheckboxHitSize().Y, ImGui.GetFrameHeight());

    public static void CenterInRow(float rowHeight, float itemHeight)
        => ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Max(0f, (rowHeight - itemHeight) * 0.5f));

    public static void RowText(string text, float rowHeight)
    {
        var size = ImGui.CalcTextSize(text);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(size.X, rowHeight));
        ImGui.GetWindowDrawList().AddText(min + new Vector2(0f, (rowHeight - size.Y) * 0.5f), ImGui.GetColorU32(ImGuiCol.Text), text);
    }

    public static void RowText(string text, float rowHeight, M3TextStyle style)
    {
        using var scope = M3Text.Push(style);
        RowText(text, rowHeight);
    }

    public static void RowText(string text, float rowHeight, Vector4 color)
    {
        using var c = ImRaii.PushColor(ImGuiCol.Text, M3.TextColor(color));
        RowText(text, rowHeight);
    }

    public static void TableHeader(string text, float rowHeight)
    {
        CenterInRow(rowHeight, M3Text.Measure(text, M3TextStyle.Label).Y);
        M3Table.Header(text, center: false);
    }

    public static void RightAligned(string text, float offset = 0f, float rowHeight = 0f)
    {
        var gap = ImGui.GetContentRegionAvail().X - offset - ImGui.CalcTextSize(text).X;
        if (gap > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + gap);
        }

        if (rowHeight > 0f)
        {
            RowText(text, rowHeight);
        }
        else
        {
            ImGui.TextUnformatted(text);
        }
    }

    public static void RightAlignedFixed(string text, float width, float rowHeight)
    {
        var size = ImGui.CalcTextSize(text);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, rowHeight));
        ImGui.GetWindowDrawList().AddText(
            new Vector2(min.X + MathF.Max(0f, width - size.X), min.Y + (rowHeight - size.Y) * 0.5f),
            ImGui.GetColorU32(ImGuiCol.Text),
            text);
    }

    public static void RowTextFixed(string text, float width, float rowHeight, Vector4? color = null)
    {
        var size = ImGui.CalcTextSize(text);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, rowHeight));
        ImGui.GetWindowDrawList().AddText(
            new Vector2(min.X, min.Y + (rowHeight - size.Y) * 0.5f),
            color.HasValue ? M3.TextU32(color.Value) : ImGui.GetColorU32(ImGuiCol.Text),
            text);
    }

    public static void RowTextFixed(string text, float width, float rowHeight, M3TextStyle style)
    {
        using var scope = M3Text.Push(style);
        RowTextFixed(text, width, rowHeight);
    }

    public static void CenteredFixed(string text, float width, float rowHeight, Vector4? color = null)
    {
        var size = ImGui.CalcTextSize(text);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, rowHeight));
        ImGui.GetWindowDrawList().AddText(
            new Vector2(min.X + MathF.Max(0f, (width - size.X) * 0.5f), min.Y + (rowHeight - size.Y) * 0.5f),
            color.HasValue ? M3.TextU32(color.Value) : ImGui.GetColorU32(ImGuiCol.Text),
            text);
    }

    public static string? GetActiveInputText(uint id)
    {
        if (id == 0 || ImGuiP.GetActiveID() != id)
        {
            return null;
        }

        var state = ImGuiP.GetInputTextState(id);
        if (state.IsNull)
        {
            return null;
        }

        if (state.CurLenW > 0)
        {
            var len = Math.Min(state.CurLenW, state.TextW.Size);
            if (len > 0)
            {
                return new string(MemoryMarshal.Cast<ushort, char>(state.TextW.AsSpan().Slice(0, len)));
            }
        }

        if (state.TextAIsValid && state.CurLenA > 0)
        {
            var len = Math.Min(state.CurLenA, state.TextA.Size);
            if (len > 0)
            {
                return Encoding.UTF8.GetString(state.TextA.AsSpan().Slice(0, len));
            }
        }

        return null;
    }

    public static float ActiveNumberFieldWidth(ref uint activeId, float currentWidth, bool steppers, string? unit = null)
    {
        var activeText = GetActiveInputText(activeId);
        if (activeText != null)
        {
            return MathF.Max(currentWidth, M3Widgets.NumberFieldWidth(activeText, steppers, unit));
        }

        if (activeId != 0)
        {
            activeId = 0;
        }

        return currentWidth;
    }

    public static void TrackActiveInput(ref uint activeId, uint prevActiveId)
    {
        var currentActiveId = ImGuiP.GetActiveID();
        if (currentActiveId != 0 && currentActiveId != prevActiveId && !ImGuiP.GetInputTextState(currentActiveId).IsNull)
        {
            activeId = currentActiveId;
        }
    }

    public static void Centered(string text)
    {
        var gap = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) * 0.5f;
        if (gap > 0f)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + gap);
        }

        ImGui.TextUnformatted(text);
    }

    public static void Text(string text, Vector4 color)
    {
        using var c = ImRaii.PushColor(ImGuiCol.Text, M3.TextColor(color));
        ImGui.TextUnformatted(text);
    }

    public static void Text(string text, uint color)
    {
        using var c = ImRaii.PushColor(ImGuiCol.Text, TextColor(color));
        ImGui.TextUnformatted(text);
    }

    public static Vector4 TextColor(uint color)
        => M3.TextColor(ImGui.ColorConvertU32ToFloat4(color));

    public static void Framed(string text, Vector4 fill, Vector2 size = default, Vector4? textColor = null)
    {
        var padding = ImGui.GetStyle().FramePadding;
        var textSize = ImGui.CalcTextSize(text);
        if (size.X <= 0f)
        {
            size.X = textSize.X + 2 * padding.X;
        }

        if (size.Y <= 0f)
        {
            size.Y = textSize.Y + 2 * padding.Y;
        }

        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        var drawList = ImGui.GetWindowDrawList();
        var filled = fill.W > 0f;
        if (filled)
        {
            drawList.AddRectFilled(min, max, M3.U32(fill), MathF.Min(M3.ShapeSmall, size.Y * 0.5f));
        }

        var color = textColor ?? (filled ? M3.ContentOn(fill) : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        drawList.PushClipRect(min, max, true);
        drawList.AddText(min + (size - textSize) * 0.5f, M3.TextU32(color), text);
        drawList.PopClipRect();
        ImGui.Dummy(size);
    }

    public static void Framed(string text, uint fill, Vector2 size = default, uint textColor = 0)
        => Framed(text, ImGui.ColorConvertU32ToFloat4(fill), size, textColor == 0 ? null : ImGui.ColorConvertU32ToFloat4(textColor));

    public readonly record struct TextFieldResult(bool Changed, bool Active, bool Deactivated, bool DeactivatedAfterEdit)
    {
        public bool SubmittedWithEnter
            => Deactivated && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));
    }

    private readonly record struct TextFieldState(uint InputId, bool Edited, int Frame);

    private static readonly Dictionary<uint, TextFieldState> _textFields = [];
    private static readonly Dictionary<uint, (string Text, int Frame)> _commitTexts = [];

    public static TextFieldResult TextField(string id, string hint, ref string text, float width, int maxLength = 256)
    {
        var key = ImGui.GetID(id);
        var frame = ImGui.GetFrameCount();
        var hadState = _textFields.TryGetValue(key, out var state);
        var wasActive = hadState && frame - state.Frame <= 1;
        if (hadState && !wasActive)
        {
            _textFields.Remove(key);
        }

        var prevActiveId = ImGuiP.GetActiveID();
        var changed = M3TextField.Draw(id, hint, ref text, width, maxLength);
        var activeId = ImGuiP.GetActiveID();

        var isActive = ImGui.IsItemActive()
         || wasActive && state.InputId != 0 && activeId == state.InputId
         || activeId != 0 && activeId != prevActiveId && !ImGuiP.GetInputTextState(activeId).IsNull;
        if (isActive)
        {
            var edited = (wasActive && state.Edited) || changed;
            _textFields[key] = new TextFieldState(activeId, edited, frame);
            return new TextFieldResult(changed, true, false, false);
        }

        if (wasActive)
        {
            _textFields.Remove(key);
            var cancelled = ImGui.IsKeyPressed(ImGuiKey.Escape);
            var edited = (state.Edited || changed) && !cancelled;
            return new TextFieldResult(changed, false, true, edited);
        }

        var immediateDeactivated = changed && !ImGui.IsKeyPressed(ImGuiKey.Escape);
        return new TextFieldResult(changed, false, immediateDeactivated, immediateDeactivated);
    }

    public static bool CommitField(string id, string hint, string current, out string committed, float width, int maxLength = 256)
    {
        var key = ImGui.GetID(id);
        var frame = ImGui.GetFrameCount();
        var hadBuffer = _commitTexts.TryGetValue(key, out var buffer);
        var editing = hadBuffer && frame - buffer.Frame <= 1;
        if (hadBuffer && !editing)
        {
            _commitTexts.Remove(key);
        }

        var text = editing ? buffer.Text : current;
        var result = TextField(id, hint, ref text, width, maxLength);
        committed = text;

        if (result.Active)
        {
            _commitTexts[key] = (text, frame);
            return false;
        }

        if (editing)
        {
            _commitTexts.Remove(key);
        }

        return result.DeactivatedAfterEdit && text != current;
    }

    public static void CenteredIcon(FontAwesomeIcon icon, Vector4 color, string? tooltip = null)
    {
        var size = M3Draw.MeasureIcon(icon);
        var line = ImGui.GetTextLineHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, line));
        M3Draw.Icon(ImGui.GetWindowDrawList(), icon, start + new Vector2((width - size.X) * 0.5f, (line - size.Y) * 0.5f), color);
        if (tooltip != null)
        {
            M3Tooltip.Hovered(tooltip);
        }
    }

    public static void HoverIcon(ISharedImmediateTexture icon, Vector2 size)
    {
        if (icon.TryGetWrap(out var wrap, out _))
        {
            HoverIcon(wrap, size);
        }
        else
        {
            ImGui.Dummy(size);
        }
    }

    public static void GameIcon(IDalamudTextureWrap icon, Vector2 size)
    {
        ImGui.Dummy(size);
        var min = ImGui.GetItemRectMin();
        M3ActionIcon.Image(ImGui.GetWindowDrawList(), icon, min, min + size, M3.ShapeExtraSmall);
    }

    public static void HoverIcon(IDalamudTextureWrap icon, Vector2 size)
    {
        GameIcon(icon, size);
        HoverIconTooltip(icon, size);
    }

    public static void HoverIconTooltip(IDalamudTextureWrap icon, Vector2 drawnSize, string? text = null)
    {
        var full = new Vector2(icon.Width, icon.Height);
        if (drawnSize.X >= full.X && drawnSize.Y >= full.Y && string.IsNullOrEmpty(text))
        {
            return;
        }

        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            return;
        }

        using var tooltip = ImRaii.Tooltip();
        if (drawnSize.X < full.X || drawnSize.Y < full.Y)
        {
            ImGui.Image(icon.Handle, full);
        }

        if (!string.IsNullOrEmpty(text))
        {
            ImGui.TextUnformatted(text);
        }
    }
}
