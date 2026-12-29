using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Ipc.Exceptions;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GatherBuddy.Plugin;

internal static class MappingTheRealmNavigation
{
    private const float ProgressLookahead = 15f;
    private const float LandingProbeHeight = 2f;
    private const float LandingProbeExtent = 0.25f;
    private const float MaxLandingDistance = 3f;
    private const float MaxLandingHeightDifference = 2.5f;
    private const int LandingAttemptTimeoutMs = 1000;
    private const int LandingSearchTimeoutMs = 6000;

    private static readonly float[] LandingRadii = [2f, 3f, 1f];
    private static readonly float[] LandingTurns = [0f, 0.5f, 0.25f, 0.75f, 0.125f, 0.625f, 0.875f, 0.375f];

    private sealed class Route(Vector3[] waypoints, Vector3 origin, bool fly, bool planned)
    {
        private int _index;

        internal bool Planned
            => planned;

        internal int Remaining
            => waypoints.Length - _index;

        internal List<Vector3> RemainingWaypoints()
            => [.. waypoints.AsSpan(_index)];

        internal void Advance(Vector3 position)
        {
            var start = _index == 0 ? origin : waypoints[_index - 1];
            var closest = _index;
            var closestDistance = float.MaxValue;
            var travelled = 0f;
            for (var i = _index; i < waypoints.Length && travelled <= ProgressLookahead; ++i)
            {
                var end = waypoints[i];
                var segment = Flatten(end - start);
                var offset = Flatten(position - start);
                var lengthSquared = segment.LengthSquared();
                var progress = lengthSquared > 0f ? Math.Clamp(Vector3.Dot(offset, segment) / lengthSquared, 0f, 1f) : 1f;
                var distance = Vector3.DistanceSquared(offset, segment * progress);
                if (distance < closestDistance)
                {
                    closest = i;
                    closestDistance = distance;
                }

                travelled += i == _index ? segment.Length() * (1f - progress) : segment.Length();
                start = end;
            }

            _index = closest;
        }

        private Vector3 Flatten(Vector3 vector)
            => fly ? vector : vector with { Y = 0f };
    }

    private static Route? _route;
    private static Vector3[] _lastGroundPath = [];

    internal static bool IsReady()
    {
        if (!MappingTheRealm.IsReady())
        {
            return false;
        }

        var status = MappingTheRealm.GetMeshStatus();
        return status.GroundReady || !status.IsBuilding && (status.FlightReady || status.Progress >= 1f);
    }

    internal static float BuildProgress()
    {
        var status = MappingTheRealm.GetMeshStatus();
        return status.IsBuilding ? status.Progress : -1f;
    }

    internal static async Task<List<Vector3>> Pathfind(Vector3 from, Vector3 to, bool fly, CancellationToken token)
    {
        var path = await MappingTheRealm.CalculatePath(from, to, fly, token).ConfigureAwait(false);
        if (path.Length == 1)
        {
            path = [from, path[0]];
        }

        if (!fly)
        {
            Volatile.Write(ref _lastGroundPath, path);
        }

        return [.. path];
    }

    internal static async Task<List<Vector3>> PathfindNear(Vector3 from, Vector3 to, bool fly, CancellationToken token)
    {
        var path = await Pathfind(from, to, fly, token).ConfigureAwait(false);
        if (path.Count > 0 || !fly)
        {
            return path;
        }

        var deadline = Environment.TickCount64 + LandingSearchTimeoutMs;
        var heading = MathF.Atan2(from.Z - to.Z, from.X - to.X);
        foreach (var radius in LandingRadii)
        {
            foreach (var turn in LandingTurns)
            {
                if (Environment.TickCount64 >= deadline)
                {
                    return [];
                }

                if (FindLanding(to, radius, heading + turn * MathF.Tau) is not { } landing)
                {
                    continue;
                }

                path = await TryFlyTo(from, landing, token).ConfigureAwait(false);
                if (path.Count > 0)
                {
                    GatherBuddy.Log.Debug($"MappingTheRealm can't land at {to}, landing at {landing} instead.");
                    return path;
                }
            }
        }

        return [];
    }

    private static Vector3? FindLanding(Vector3 to, float radius, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        var probe = to + new Vector3(cos * radius, LandingProbeHeight, sin * radius);
        return MappingTheRealm.GetFloor(probe, true, LandingProbeExtent) is { } floor
         && Vector2.Distance(new(floor.X, floor.Z), new(to.X, to.Z)) <= MaxLandingDistance
         && MathF.Abs(floor.Y - to.Y) <= MaxLandingHeightDifference
                ? floor
                : null;
    }

    private static async Task<List<Vector3>> TryFlyTo(Vector3 from, Vector3 landing, CancellationToken token)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
        attempt.CancelAfter(LandingAttemptTimeoutMs);
        try
        {
            return await Pathfind(from, landing, true, attempt.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return [];
        }
    }

    internal static bool IsRunning()
        => CurrentRoute() != null;

    internal static bool IsPlanning()
        => CurrentRoute() is { Planned: true } && !MappingTheRealm.IsMoving();

    internal static bool IsUsedByOthers()
    {
        try
        {
            return !MappingTheRealm.IsPathingForCaller()
             && (MappingTheRealm.IsPathing() || Volatile.Read(ref _route) == null && MappingTheRealm.IsMoving());
        }
        catch (IpcNotReadyError)
        {
            return false;
        }
    }

    internal static int NumWaypoints()
        => CurrentRoute()?.Remaining ?? 0;

    internal static List<Vector3> ListWaypoints()
        => CurrentRoute()?.RemainingWaypoints() ?? [];

    internal static void MoveAlong(List<Vector3> waypoints, bool fly)
    {
        if (waypoints.Count == 0)
        {
            Stop();
            return;
        }

        Vector3[] points = [.. waypoints];
        if (!fly && ShouldReplanWithJumps(points))
        {
            Start(points, false, true, () => MappingTheRealm.MoveTo(points[^1], false));
            return;
        }

        Start(points, fly, false, () => MappingTheRealm.MoveAlongPath(points, fly));
    }

    internal static bool MoveTo(Vector3 destination, bool fly)
    {
        if (!IsReady())
        {
            return false;
        }

        Start([destination], fly, true, () => MappingTheRealm.MoveTo(destination, fly));
        return true;
    }

    internal static void Stop()
    {
        Volatile.Write(ref _route, null);
        MappingTheRealm.Stop();
    }

    private static void Start(Vector3[] waypoints, bool fly, bool planned, Func<Task> begin)
    {
        var route = new Route(waypoints, Dalamud.Objects.LocalPlayer?.Position ?? waypoints[0], fly, planned);
        Volatile.Write(ref _route, route);
        _ = Dalamud.Framework.Run(() => RunAsync(route, begin));
    }

    private static async Task RunAsync(Route route, Func<Task> begin)
    {
        try
        {
            if (Volatile.Read(ref _route) != route)
            {
                return;
            }

            await MappingTheRealm.StopAsync();
            if (Volatile.Read(ref _route) == route)
            {
                await begin();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            if (Volatile.Read(ref _route) == route)
            {
                GatherBuddy.Log.Warning($"MappingTheRealm movement ended early: {e.Message}");
            }
        }
        finally
        {
            Interlocked.CompareExchange(ref _route, null, route);
        }
    }

    private static Route? CurrentRoute()
    {
        var route = Volatile.Read(ref _route);
        if (route != null && Dalamud.Framework.IsInFrameworkUpdateThread && Dalamud.Objects.LocalPlayer is { } player)
        {
            route.Advance(player.Position);
        }

        return route;
    }

    private static bool ShouldReplanWithJumps(Vector3[] waypoints)
        => !Dalamud.Conditions[ConditionFlag.InFlight]
         && !Dalamud.Conditions[ConditionFlag.Diving]
         && Volatile.Read(ref _lastGroundPath).AsSpan().EndsWith(waypoints)
         && MappingTheRealm.GetJumpsEnabled();
}
