using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GatherBuddy.AutoGather;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public sealed class NodeMarkerOverlay : IDisposable
{
    private static readonly Vector4 ColorVisible = new(0.45f, 1.00f, 0.45f, 1f);
    private static readonly Vector4 ColorPossible = new(1.00f, 0.85f, 0.35f, 1f);
    private static readonly Vector4 ColorMarker = new(0.45f, 0.80f, 1.00f, 1f);

    private const uint ShadowColor = 0xC0000000;
    private const float FadeGoneAt = 0.2f; // fully gone at this fraction of the configured fade distance

    private readonly record struct MarkerStyle(float IconSize, float Opacity, float FadeDistance);

    private readonly Dictionary<uint, ISharedImmediateTexture> _iconCache = new();

    private long _lastErrorLog;

    public void Dispose()
        => _iconCache.Clear();

    public void Draw()
    {
        if (!GatherBuddy.Config.AutoGatherConfig.HighlightNextNode)
        {
            return;
        }

        try
        {
            DrawOverlays();
        }
        catch (Exception e)
        {
            // Runs every frame - don't flood the log if something is persistently wrong.
            var now = Environment.TickCount64;
            if (now - _lastErrorLog < 10_000)
            {
                return;
            }

            _lastErrorLog = now;
            GatherBuddy.Log.Error($"[NodeMarkerOverlay] {e}");
        }
    }

    private void DrawOverlays()
    {
        var cfg = GatherBuddy.Config.AutoGatherConfig;
        var autoGather = GatherBuddy.AutoGather;
        if (autoGather == null
         || !Dalamud.ClientState.IsLoggedIn
         || !Player.Available
         || Functions.BetweenAreas()
         || Dalamud.Conditions[ConditionFlag.WatchingCutscene]
         || Dalamud.Conditions[ConditionFlag.OccupiedInCutSceneEvent])
        {
            return;
        }

        if (autoGather.GetNodeMarkerTarget() is not { } target)
        {
            return;
        }

        var player = Player.Position;
        var scale = ImGuiHelpers.GlobalScale;
        var screenHeight = ImGuiHelpers.MainViewport.Size.Y;
        var drawList = ImGui.GetBackgroundDrawList();
        var time = Environment.TickCount64 % 100_000 / 1000f;
        var style = new MarkerStyle(
            Math.Clamp(cfg.NodeMarkerIconSizePercent, 50, 200) / 100f,
            Math.Clamp(cfg.NodeMarkerOpacityPercent, 10, 100) / 100f,
            Math.Clamp(cfg.NodeMarkerFadeDistance, 0, 100));

        if (cfg.HighlightDrawLine)
        {
            DrawTargetLine(drawList, target, player, style, scale, time);
        }

        DrawMarker(drawList, target, style, scale, screenHeight, time, player);
    }

    private static Vector4 ColorOf(NodeMarkerKind kind)
        => kind switch
        {
            NodeMarkerKind.Possible => ColorPossible,
            NodeMarkerKind.MapMarker => ColorMarker,
            _ => ColorVisible,
        };


    private ISharedImmediateTexture? GetIcon(uint iconId)
    {
        if (iconId == 0)
        {
            return null;
        }

        if (!_iconCache.TryGetValue(iconId, out var texture))
        {
            texture = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(iconId));
            _iconCache[iconId] = texture;
        }

        return texture;
    }

    private static uint Fade(uint color, float factor)
    {
        var alpha = (uint)Math.Clamp((color >> 24) * factor, 0f, 255f);
        return (color & 0x00FFFFFFu) | (alpha << 24);
    }

    private static float ProximityFade(float distance, float fadeDistance)
    {
        if (fadeDistance <= 0f)
        {
            return 1f;
        }

        var gone = fadeDistance * FadeGoneAt;
        var t = Math.Clamp((distance - gone) / (fadeDistance - gone), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private void DrawMarker(ImDrawListPtr drawList, NodeMarker marker, MarkerStyle style, float scale, float screenHeight, float time,
        Vector3 player)
    {
        var opacity = style.Opacity * ProximityFade(Vector3.Distance(player, marker.Position), style.FadeDistance);
        if (opacity < 0.01f)
        {
            return; // fully faded out: nothing to draw
        }

        Dalamud.GameGui.WorldToScreen(marker.Position, out var ground, out var inView);
        if (!inView)
        {
            return;
        }

        var half = screenHeight * 0.0185f * 1.35f * style.IconSize;
        var center = new Vector2(ground.X, ground.Y - half * 1.7f);
        var accent = Fade(ImGui.ColorConvertFloat4ToU32(ColorOf(marker.Kind)), opacity);

        // Thin stem and a small ground ellipse tie the icon to the exact spot.
        DrawEllipse(drawList, ground, half * 0.55f, half * 0.24f, accent, 1.5f * scale, 8);
        drawList.AddLine(ground, new Vector2(center.X, center.Y + half), accent, 1.5f * scale);

        drawList.AddCircleFilled(center, half * 1.12f, Fade(0xB0000000, opacity), 16);

        var texture = GetIcon(marker.IconId);
        if (texture != null && texture.TryGetWrap(out var wrap, out _))
        {
            var tint = ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 1f, 1f, opacity));
            drawList.AddImage(wrap.Handle, center - new Vector2(half), center + new Vector2(half), Vector2.Zero, Vector2.One, tint);
        }
        else
        {
            drawList.AddCircleFilled(center, half * 0.5f, accent, 12); // icon not loaded (yet) or unknown: still a visible marker
        }

        DrawEllipse(drawList, center, half * 1.12f, half * 1.12f, accent, 3.5f * scale, 16);

        var phase = time * 0.9f % 1f;
        var ping = half * (1.15f + 0.5f * phase);
        DrawEllipse(drawList, center, ping, ping, Fade(accent, 1f - phase), 2f * scale, 20);
    }


    private static void DrawTargetLine(ImDrawListPtr drawList, NodeMarker marker, Vector3 player, MarkerStyle style, float scale, float time)
    {
        // Standing (almost) on top of it, horizontally: nothing left to draw a line to.
        var flatX = marker.Position.X - player.X;
        var flatZ = marker.Position.Z - player.Z;
        if (flatX * flatX + flatZ * flatZ < 2.25f)
        {
            return;
        }

        var opacity = style.Opacity * ProximityFade(Vector3.Distance(player, marker.Position), style.FadeDistance);
        if (opacity < 0.01f)
        {
            return;
        }

        var accent = Fade(ImGui.ColorConvertFloat4ToU32(ColorOf(marker.Kind) with { W = 0.9f }), opacity);
        var shadow = Fade(ShadowColor, opacity);
        var feet = new Vector3(player.X, player.Y + 0.1f, player.Z);
        var node = marker.Position + new Vector3(0f, 0.1f, 0f);

        if (!TryProjectSegment(feet, node, out var start, out var end))
        {
            return;
        }

        var delta = end - start;
        var length = delta.Length();
        if (length > 12f * scale)
        {
            DrawDashedLine(drawList, start + delta / length * (6f * scale), end, accent, shadow, scale, time);
        }
    }

    private static void DrawDashedLine(ImDrawListPtr drawList, Vector2 a, Vector2 b, uint color, uint shadowColor, float scale, float time)
    {
        var delta = b - a;
        var length = delta.Length();
        if (length < 1f)
        {
            return;
        }

        var dash = 10f * scale;
        var period = dash + 7f * scale;
        var width = 2.5f * scale;
        var shadow = 5f * scale;

        if (length / period > 200f)
        {
            drawList.AddLine(a, b, shadowColor, shadow);
            drawList.AddLine(a, b, color, width);
            return;
        }

        var unit = delta / length;
        var offset = time * 30f * scale % period;
        for (var d = offset - period; d < length; d += period)
        {
            var start = MathF.Max(d, 0f);
            var end = MathF.Min(d + dash, length);
            if (end <= start)
            {
                continue;
            }

            var p0 = a + unit * start;
            var p1 = a + unit * end;
            drawList.AddLine(p0, p1, shadowColor, shadow);
            drawList.AddLine(p0, p1, color, width);
        }
    }

    private static bool TryProjectSegment(Vector3 segmentStart, Vector3 segmentEnd, out Vector2 a, out Vector2 b)
    {
        b = default;
        if (!Dalamud.GameGui.WorldToScreen(segmentStart, out a, out _) || !IsUsable(a))
        {
            return false;
        }

        if (Dalamud.GameGui.WorldToScreen(segmentEnd, out b, out _) && IsUsable(b))
        {
            return true;
        }

        float lo = 0f, hi = 1f;
        var best = a;
        for (var i = 0; i < 18; i++)
        {
            var mid = (lo + hi) * 0.5f;
            if (Dalamud.GameGui.WorldToScreen(Vector3.Lerp(segmentStart, segmentEnd, mid), out var s, out _) && IsUsable(s))
            {
                lo = mid;
                best = s;
            }
            else
            {
                hi = mid;
            }
        }

        b = best;
        return true;
    }

    private static bool IsUsable(Vector2 p)
        => MathF.Abs(p.X) < 6000f && MathF.Abs(p.Y) < 6000f;


    private static void DrawEllipse(ImDrawListPtr drawList, Vector2 center, float radiusX, float radiusY, uint color, float thickness, int segments)
    {
        var previous = center + new Vector2(radiusX, 0f);
        for (var i = 1; i <= segments; i++)
        {
            var angle = i * MathF.PI * 2f / segments;
            var next = center + new Vector2(MathF.Cos(angle) * radiusX, MathF.Sin(angle) * radiusY);
            drawList.AddLine(previous, next, color, thickness);
            previous = next;
        }
    }
}
