using GatherBuddy.AutoGather;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GatherBuddy.Plugin;

internal static class Navigation
{
    internal enum NavBackend
    {
        None,
        NavReborn,
        MappingTheRealm,
        VNavmesh,
    }

    private const long BackendCacheTtlMs = 1000;
    private static int _cachedBackend;
    private static int _cachedPreference;
    private static int _movingBackend;
    private static long _backendCacheTicks;

    internal static NavBackend ActiveBackend
    {
        get
        {
            var now = Environment.TickCount64;
            var preference = GatherBuddy.Config?.AutoGatherConfig.NavigationPlugin ?? NavigationPlugin.Auto;
            var lastCheck = Volatile.Read(ref _backendCacheTicks);
            if (lastCheck != 0 && now - lastCheck < BackendCacheTtlMs && Volatile.Read(ref _cachedPreference) == (int)preference)
            {
                return (NavBackend)Volatile.Read(ref _cachedBackend);
            }

            var backend = Resolve(preference);
            Volatile.Write(ref _cachedBackend, (int)backend);
            Volatile.Write(ref _cachedPreference, (int)preference);
            Volatile.Write(ref _backendCacheTicks, now);
            StopReplacedBackend(backend);
            return backend;
        }
    }

    private static NavBackend Resolve(NavigationPlugin preference)
        => preference switch
        {
            NavigationPlugin.NavReborn => NavReborn.Enabled ? NavBackend.NavReborn : NavBackend.None,
            NavigationPlugin.MappingTheRealm => MappingTheRealm.Enabled ? NavBackend.MappingTheRealm : NavBackend.None,
            NavigationPlugin.VNavmesh => VNavmesh.Enabled ? NavBackend.VNavmesh : NavBackend.None,
            _ => NavReborn.Enabled ? NavBackend.NavReborn
                : MappingTheRealm.Enabled ? NavBackend.MappingTheRealm
                : VNavmesh.Enabled ? NavBackend.VNavmesh
                : NavBackend.None,
        };

    private static void StopReplacedBackend(NavBackend backend)
    {
        var moving = Volatile.Read(ref _movingBackend);
        if (moving != (int)NavBackend.None && moving != (int)backend
         && Interlocked.CompareExchange(ref _movingBackend, (int)NavBackend.None, moving) == moving)
        {
            _ = Dalamud.Framework.RunOnFrameworkThread(() => StopBackend((NavBackend)moving));
        }
    }

    private static void StopBackend(NavBackend backend)
    {
        switch (backend)
        {
            case NavBackend.NavReborn when NavReborn.Enabled:
            NavReborn.Move.Stop();
            break;
            case NavBackend.MappingTheRealm when MappingTheRealm.Enabled:
            MappingTheRealmNavigation.Stop();
            break;
            case NavBackend.VNavmesh when VNavmesh.Enabled:
            VNavmesh.Path.Stop();
            break;
        }
    }

    private static NavBackend BeginMoving()
    {
        var backend = ActiveBackend;
        Volatile.Write(ref _movingBackend, (int)backend);
        return backend;
    }

    internal static bool Enabled
        => ActiveBackend != NavBackend.None;

    internal static bool IsControlledElsewhere
        => MappingTheRealm.Enabled && MappingTheRealmNavigation.IsUsedByOthers();

    internal static bool IsAvailable(NavigationPlugin plugin)
        => Resolve(plugin) != NavBackend.None;

    internal static string ActivePluginName
        => ActiveBackend switch
        {
            NavBackend.NavReborn => "NavReborn",
            NavBackend.MappingTheRealm => "MappingTheRealm",
            NavBackend.VNavmesh => "vnavmesh",
            _ => "None",
        };

    internal static readonly Func<bool> IsReady = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Mesh.IsReady(),
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsReady(),
        NavBackend.VNavmesh => VNavmesh.Nav.IsReady(),
        _ => false,
    };

    internal static readonly Func<float> BuildProgress = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Mesh.BuildProgress(),
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.BuildProgress(),
        NavBackend.VNavmesh => VNavmesh.Nav.BuildProgress(),
        _ => -1f,
    };

    internal static readonly Func<bool> Reload = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Mesh.Reload(),
        NavBackend.VNavmesh => VNavmesh.Nav.Reload(),
        _ => false,
    };

    internal static readonly Func<bool> Rebuild = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Mesh.Rebuild(),
        NavBackend.VNavmesh => VNavmesh.Nav.Rebuild(),
        _ => false,
    };

    internal static readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Pathfind = (from, to, fly) => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Pathfind.Compute(from, to, fly),
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, CancellationToken.None),
        NavBackend.VNavmesh => VNavmesh.Nav.Pathfind(from, to, fly),
        _ => Task.FromResult(new List<Vector3>()),
    };

    internal static readonly Func<Vector3, Vector3, bool, float, Task<List<Vector3>>> PathfindWithTolerance = (from, to, fly, range) => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Pathfind.ComputeInRange(from, to, fly, range),
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, CancellationToken.None),
        NavBackend.VNavmesh => VNavmesh.Nav.PathfindWithTolerance(from, to, fly, range),
        _ => Task.FromResult(new List<Vector3>()),
    };

    internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> PathfindCancelable = (from, to, fly, cancel) => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Pathfind.ComputeCancelable(from, to, fly, cancel),
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, cancel),
        NavBackend.VNavmesh => VNavmesh.Nav.PathfindCancelable(from, to, fly, cancel),
        _ => Task.FromResult(new List<Vector3>()),
    };

    internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> PathfindNearCancelable = (from, to, fly, cancel) => ActiveBackend switch
    {
        NavBackend.MappingTheRealm => MappingTheRealmNavigation.PathfindNear(from, to, fly, cancel),
        _ => PathfindCancelable(from, to, fly, cancel),
    };

    internal static readonly Action PathfindCancelAll = () =>
    {
        switch (ActiveBackend)
        {
            case NavBackend.NavReborn:
            NavReborn.Pathfind.CancelAll();
            break;
            case NavBackend.VNavmesh:
            VNavmesh.Nav.PathfindCancelAll();
            break;
        }
    };

    internal static readonly Func<bool> PathfindInProgress = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Pathfind.IsInProgress(),
        NavBackend.MappingTheRealm => MappingTheRealm.IsPathfinding(),
        NavBackend.VNavmesh => VNavmesh.Nav.PathfindInProgress(),
        _ => false,
    };

    internal static readonly Func<int> PathfindNumQueued = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Pathfind.QueuedCount(),
        NavBackend.VNavmesh => VNavmesh.Nav.PathfindNumQueued(),
        _ => 0,
    };

    internal static readonly Func<bool> IsAutoLoad = () => ActiveBackend switch
    {
        NavBackend.NavReborn => NavReborn.Config.GetAutoLoad(),
        NavBackend.VNavmesh => VNavmesh.Nav.IsAutoLoad(),
        _ => false,
    };

    internal static readonly Action<bool> SetAutoLoad = value =>
    {
        switch (ActiveBackend)
        {
            case NavBackend.NavReborn:
            NavReborn.Config.SetAutoLoad(value);
            break;
            case NavBackend.VNavmesh:
            VNavmesh.Nav.SetAutoLoad(value);
            break;
        }
    };

    internal static class Query
    {
        internal static class Mesh
        {
            /// <summary>
            /// Returns the nearest point on the ground to the given position,
            /// within the specified horizontal and vertical range (box-shaped).
            /// </summary>
            internal static readonly Func<Vector3, float, float, Vector3?> NearestPoint = (point, halfExtentXZ, halfExtentY) => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Query.Mesh.FindNearestPoint(point, halfExtentXZ, halfExtentY, true),
                NavBackend.MappingTheRealm => MappingTheRealm.GetNearestPointOnMesh(point, halfExtentXZ, halfExtentY),
                NavBackend.VNavmesh => VNavmesh.Query.Mesh.NearestPoint(point, halfExtentXZ, halfExtentY),
                _ => null,
            };

            /// <summary>
            /// Returns the highest point on the mesh within the specified horizontal
            /// range (box-shaped) that is not above the given position.
            /// </summary>
            internal static readonly Func<Vector3, bool, float, Vector3?> PointOnFloor = (point, allowUnreachable, halfExtentXZ) => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Query.Mesh.FindPointOnFloor(point, halfExtentXZ, allowUnreachable),
                NavBackend.MappingTheRealm => MappingTheRealm.GetFloor(point, allowUnreachable, halfExtentXZ),
                NavBackend.VNavmesh => VNavmesh.Query.Mesh.PointOnFloor(point, allowUnreachable, halfExtentXZ),
                _ => null,
            };
        }
    }

    internal static class Path
    {
        internal static readonly Action<List<Vector3>, bool> MoveTo = (waypoints, fly) =>
        {
            switch (BeginMoving())
            {
                case NavBackend.NavReborn:
                NavReborn.Move.FollowWaypoints(waypoints, fly);
                break;
                case NavBackend.MappingTheRealm:
                MappingTheRealmNavigation.MoveAlong(waypoints, fly);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.Path.MoveTo(waypoints, fly);
                break;
            }
        };

        internal static readonly Action Stop = () =>
        {
            var backend = ActiveBackend;
            Volatile.Write(ref _movingBackend, (int)NavBackend.None);
            StopBackend(backend);
        };

        internal static readonly Func<bool> IsRunning = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.IsFollowing(),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsRunning(),
            NavBackend.VNavmesh => VNavmesh.Path.IsRunning(),
            _ => false,
        };

        internal static readonly Func<bool> IsPlanning = () => ActiveBackend switch
        {
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsPlanning(),
            _ => false,
        };

        internal static readonly Func<int> NumWaypoints = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.WaypointCount(),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.NumWaypoints(),
            NavBackend.VNavmesh => VNavmesh.Path.NumWaypoints(),
            _ => 0,
        };

        internal static readonly Func<List<Vector3>> ListWaypoints = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.GetWaypoints(),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.ListWaypoints(),
            NavBackend.VNavmesh => VNavmesh.Path.ListWaypoints(),
            _ => [],
        };

        internal static readonly Func<bool> GetMovementAllowed = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.GetMovementAllowed(),
            NavBackend.MappingTheRealm => true,
            NavBackend.VNavmesh => VNavmesh.Path.GetMovementAllowed(),
            _ => false,
        };

        internal static readonly Action<bool> SetMovementAllowed = value =>
        {
            switch (ActiveBackend)
            {
                case NavBackend.NavReborn:
                NavReborn.Move.SetMovementAllowed(value);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.Path.SetMovementAllowed(value);
                break;
            }
        };

        internal static readonly Func<bool> GetAlignCamera = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Config.GetAlignCamera(),
            NavBackend.VNavmesh => VNavmesh.Path.GetAlignCamera(),
            _ => false,
        };

        internal static readonly Action<bool> SetAlignCamera = value =>
        {
            switch (ActiveBackend)
            {
                case NavBackend.NavReborn:
                NavReborn.Config.SetAlignCamera(value);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.Path.SetAlignCamera(value);
                break;
            }
        };

        internal static readonly Func<float> GetTolerance = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.GetWaypointTolerance(),
            NavBackend.VNavmesh => VNavmesh.Path.GetTolerance(),
            _ => 0f,
        };

        internal static readonly Action<float> SetTolerance = value =>
        {
            switch (ActiveBackend)
            {
                case NavBackend.NavReborn:
                NavReborn.Move.SetWaypointTolerance(value);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.Path.SetTolerance(value);
                break;
            }
        };
    }

    internal static class SimpleMove
    {
        internal static readonly Func<Vector3, bool, bool> PathfindAndMoveTo = (destination, fly) => BeginMoving() switch
        {
            NavBackend.NavReborn => NavReborn.Move.To(destination, fly),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.MoveTo(destination, fly),
            NavBackend.VNavmesh => VNavmesh.SimpleMove.PathfindAndMoveTo(destination, fly),
            _ => false,
        };

        internal static readonly Func<Vector3, bool, float, bool> PathfindAndMoveCloseTo = (destination, fly, range) => BeginMoving() switch
        {
            NavBackend.NavReborn => NavReborn.Move.ToInRange(destination, fly, range),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.MoveTo(destination, fly),
            NavBackend.VNavmesh => VNavmesh.SimpleMove.PathfindAndMoveCloseTo(destination, fly, range),
            _ => false,
        };

        internal static readonly Func<bool> PathfindInProgress = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Move.IsPathfinding(),
            NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsPlanning(),
            NavBackend.VNavmesh => VNavmesh.SimpleMove.PathfindInProgress(),
            _ => false,
        };
    }

    internal static class Window
    {
        internal static readonly Func<bool> IsOpen = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Window.IsOpen(),
            NavBackend.VNavmesh => VNavmesh.Window.IsOpen(),
            _ => false,
        };

        internal static readonly Action<bool> SetOpen = value =>
        {
            switch (ActiveBackend)
            {
                case NavBackend.NavReborn:
                NavReborn.Window.SetOpen(value);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.Window.SetOpen(value);
                break;
            }
        };
    }

    internal static class DTR
    {
        internal static readonly Func<bool> IsShown = () => ActiveBackend switch
        {
            NavBackend.NavReborn => NavReborn.Config.GetShowDTR(),
            NavBackend.VNavmesh => VNavmesh.DTR.IsShown(),
            _ => false,
        };

        internal static readonly Action<bool> SetShown = value =>
        {
            switch (ActiveBackend)
            {
                case NavBackend.NavReborn:
                NavReborn.Config.SetShowDTR(value);
                break;
                case NavBackend.VNavmesh:
                VNavmesh.DTR.SetShown(value);
                break;
            }
        };
    }
}
