using GatherBuddy.AutoGather;
using GatherBuddy.Utility;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

#pragma warning disable CS0649 // Field is never assigned to, and will always have its default value
namespace GatherBuddy.Plugin
{
    internal static class IPCSubscriber
    {
        public static bool IsReady(string pluginName)
            => ReflectionHelpers.IsPluginLoaded(pluginName);
    }

    internal static class NavReborn
    {
        static NavReborn()
        {
            EzIPC.Init(typeof(NavReborn), "NavReborn");
            Debug.Assert(ApiVersion != null);
        }

        internal static bool Enabled
            => IPCSubscriber.IsReady("NavReborn");

        [EzIPC("NavReborn.ApiVersion", applyPrefix: false)]
        internal static readonly Func<(int Major, int Minor)> ApiVersion;

        internal static class Mesh
        {
            static Mesh()
            {
                EzIPC.Init(typeof(Mesh), "NavReborn");
                Debug.Assert(IsVolumeLoading != null);
                Debug.Assert(HasVolume != null);
                Debug.Assert(CurrentKey != null);
                Debug.Assert(IsReady != null);
                Debug.Assert(BuildProgress != null);
                Debug.Assert(Reload != null);
                Debug.Assert(Rebuild != null);
            }

            [EzIPC("NavReborn.Mesh.IsReady", applyPrefix: false)]
            internal static readonly Func<bool> IsReady;

            [EzIPC("NavReborn.Mesh.BuildProgress", applyPrefix: false)]
            internal static readonly Func<float> BuildProgress;

            [EzIPC("NavReborn.Mesh.Reload", applyPrefix: false)]
            internal static readonly Func<bool> Reload;

            [EzIPC("NavReborn.Mesh.Rebuild", applyPrefix: false)]
            internal static readonly Func<bool> Rebuild;

            [EzIPC("NavReborn.Mesh.IsVolumeLoading", applyPrefix: false)]
            internal static readonly Func<bool> IsVolumeLoading;

            [EzIPC("NavReborn.Mesh.HasVolume", applyPrefix: false)]
            internal static readonly Func<bool> HasVolume;

            [EzIPC("NavReborn.Mesh.CurrentKey", applyPrefix: false)]
            internal static readonly Func<string> CurrentKey;
        }

        internal static class Pathfind
        {
            static Pathfind()
            {
                EzIPC.Init(typeof(Pathfind), "NavReborn");
                Debug.Assert(RunningCount != null);
                Debug.Assert(ComputeAvoiding != null);
                Debug.Assert(ComputeEx != null);
                Debug.Assert(ComputeTyped != null);
                Debug.Assert(ComputeTypedEx != null);
                Debug.Assert(Compute != null);
                Debug.Assert(ComputeInRange != null);
                Debug.Assert(ComputeCancelable != null);
                Debug.Assert(CancelAll != null);
                Debug.Assert(IsInProgress != null);
                Debug.Assert(QueuedCount != null);
            }

            [EzIPC("NavReborn.Pathfind.Compute", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Compute;

            [EzIPC("NavReborn.Pathfind.ComputeInRange", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, float, Task<List<Vector3>>> ComputeInRange;

            [EzIPC("NavReborn.Pathfind.ComputeCancelable", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> ComputeCancelable;

            [EzIPC("NavReborn.Pathfind.CancelAll", applyPrefix: false)]
            internal static readonly Action CancelAll;

            [EzIPC("NavReborn.Pathfind.IsInProgress", applyPrefix: false)]
            internal static readonly Func<bool> IsInProgress;

            [EzIPC("NavReborn.Pathfind.QueuedCount", applyPrefix: false)]
            internal static readonly Func<int> QueuedCount;

            [EzIPC("NavReborn.Pathfind.RunningCount", applyPrefix: false)]
            internal static readonly Func<int> RunningCount;

            [EzIPC("NavReborn.Pathfind.ComputeAvoiding", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, Vector3, float, Task<List<Vector3>>> ComputeAvoiding;

            [EzIPC("NavReborn.Pathfind.ComputeEx", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, float, Vector3?, float, CancellationToken, Task<List<Vector3>>> ComputeEx;

            [EzIPC("NavReborn.Pathfind.ComputeTyped", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, Task<List<(Vector3 Position, byte Type)>>> ComputeTyped;

            [EzIPC("NavReborn.Pathfind.ComputeTypedEx", applyPrefix: false)]
            internal static readonly Func<Vector3, Vector3, bool, float, Vector3?, float, CancellationToken, Task<List<(Vector3 Position, byte Type)>>> ComputeTypedEx;
        }

        internal static class Query
        {
            internal static class Mesh
            {
                static Mesh()
                {
                    EzIPC.Init(typeof(Mesh), "NavReborn");
                    Debug.Assert(FindNearestPoint != null);
                    Debug.Assert(FindPointOnFloor != null);
                    Debug.Assert(IsPointOnMesh != null);
                    Debug.Assert(HasLineOfSight != null);
                    Debug.Assert(FindMapFlagPoint != null);
                }

                [EzIPC("NavReborn.Query.Mesh.FindNearestPoint", applyPrefix: false)]
                internal static readonly Func<Vector3, float, float, bool, Vector3?> FindNearestPoint;

                [EzIPC("NavReborn.Query.Mesh.FindPointOnFloor", applyPrefix: false)]
                internal static readonly Func<Vector3, float, bool, Vector3?> FindPointOnFloor;

                [EzIPC("NavReborn.Query.Mesh.IsPointOnMesh", applyPrefix: false)]
                internal static readonly Func<Vector3, float, bool, bool> IsPointOnMesh;

                [EzIPC("NavReborn.Query.Mesh.HasLineOfSight", applyPrefix: false)]
                internal static readonly Func<Vector3, Vector3, bool, bool> HasLineOfSight;

                [EzIPC("NavReborn.Query.Mesh.FindMapFlagPoint", applyPrefix: false)]
                internal static readonly Func<Vector3?> FindMapFlagPoint;
            }

            internal static class Volume
            {
                static Volume()
                {
                    EzIPC.Init(typeof(Volume), "NavReborn");
                    Debug.Assert(FindNearestPoint != null);
                    Debug.Assert(IsPointEmpty != null);
                    Debug.Assert(HasLineOfSight != null);
                }

                [EzIPC("NavReborn.Query.Volume.FindNearestPoint", applyPrefix: false)]
                internal static readonly Func<Vector3, float, float, Vector3?> FindNearestPoint;

                [EzIPC("NavReborn.Query.Volume.IsPointEmpty", applyPrefix: false)]
                internal static readonly Func<Vector3, bool> IsPointEmpty;

                [EzIPC("NavReborn.Query.Volume.HasLineOfSight", applyPrefix: false)]
                internal static readonly Func<Vector3, Vector3, bool> HasLineOfSight;
            }
        }

        internal static class Move
        {
            static Move()
            {
                EzIPC.Init(typeof(Move), "NavReborn");
                Debug.Assert(GetDestinationTolerance != null);
                Debug.Assert(SetDestinationTolerance != null);
                Debug.Assert(ToAvoiding != null);
                Debug.Assert(ToMapFlag != null);
                Debug.Assert(FollowWaypointsInRange != null);
                Debug.Assert(FollowTypedWaypoints != null);
                Debug.Assert(FollowTypedWaypointsInRange != null);
                Debug.Assert(IsActive != null);
                Debug.Assert(IsFlying != null);
                Debug.Assert(Destination != null);
                Debug.Assert(RemainingDistance != null);
                Debug.Assert(GetTypedWaypoints != null);
                Debug.Assert(To != null);
                Debug.Assert(ToInRange != null);
                Debug.Assert(FollowWaypoints != null);
                Debug.Assert(Stop != null);
                Debug.Assert(IsFollowing != null);
                Debug.Assert(IsPathfinding != null);
                Debug.Assert(WaypointCount != null);
                Debug.Assert(GetWaypoints != null);
                Debug.Assert(GetMovementAllowed != null);
                Debug.Assert(SetMovementAllowed != null);
                Debug.Assert(GetWaypointTolerance != null);
                Debug.Assert(SetWaypointTolerance != null);
            }

            [EzIPC("NavReborn.Move.To", applyPrefix: false)]
            internal static readonly Func<Vector3, bool, bool> To;

            [EzIPC("NavReborn.Move.ToInRange", applyPrefix: false)]
            internal static readonly Func<Vector3, bool, float, bool> ToInRange;

            [EzIPC("NavReborn.Move.FollowWaypoints", applyPrefix: false)]
            internal static readonly Action<List<Vector3>, bool> FollowWaypoints;

            [EzIPC("NavReborn.Move.Stop", applyPrefix: false)]
            internal static readonly Action Stop;

            [EzIPC("NavReborn.Move.IsFollowing", applyPrefix: false)]
            internal static readonly Func<bool> IsFollowing;

            [EzIPC("NavReborn.Move.IsPathfinding", applyPrefix: false)]
            internal static readonly Func<bool> IsPathfinding;

            [EzIPC("NavReborn.Move.WaypointCount", applyPrefix: false)]
            internal static readonly Func<int> WaypointCount;

            [EzIPC("NavReborn.Move.GetWaypoints", applyPrefix: false)]
            internal static readonly Func<List<Vector3>> GetWaypoints;

            [EzIPC("NavReborn.Move.GetMovementAllowed", applyPrefix: false)]
            internal static readonly Func<bool> GetMovementAllowed;

            [EzIPC("NavReborn.Move.SetMovementAllowed", applyPrefix: false)]
            internal static readonly Action<bool> SetMovementAllowed;

            [EzIPC("NavReborn.Move.GetWaypointTolerance", applyPrefix: false)]
            internal static readonly Func<float> GetWaypointTolerance;

            [EzIPC("NavReborn.Move.SetWaypointTolerance", applyPrefix: false)]
            internal static readonly Action<float> SetWaypointTolerance;

            [EzIPC("NavReborn.Move.GetDestinationTolerance", applyPrefix: false)]
            internal static readonly Func<float> GetDestinationTolerance;

            [EzIPC("NavReborn.Move.SetDestinationTolerance", applyPrefix: false)]
            internal static readonly Action<float> SetDestinationTolerance;

            [EzIPC("NavReborn.Move.ToAvoiding", applyPrefix: false)]
            internal static readonly Func<Vector3, bool, float, Vector3, float, bool> ToAvoiding;

            [EzIPC("NavReborn.Move.ToMapFlag", applyPrefix: false)]
            internal static readonly Func<bool, bool> ToMapFlag;

            [EzIPC("NavReborn.Move.FollowWaypointsInRange", applyPrefix: false)]
            internal static readonly Action<List<Vector3>, bool, float> FollowWaypointsInRange;

            [EzIPC("NavReborn.Move.FollowTypedWaypoints", applyPrefix: false)]
            internal static readonly Action<List<(Vector3 Position, byte Type)>, bool> FollowTypedWaypoints;

            [EzIPC("NavReborn.Move.FollowTypedWaypointsInRange", applyPrefix: false)]
            internal static readonly Action<List<(Vector3 Position, byte Type)>, bool, float> FollowTypedWaypointsInRange;

            [EzIPC("NavReborn.Move.IsActive", applyPrefix: false)]
            internal static readonly Func<bool> IsActive;

            [EzIPC("NavReborn.Move.IsFlying", applyPrefix: false)]
            internal static readonly Func<bool> IsFlying;

            [EzIPC("NavReborn.Move.Destination", applyPrefix: false)]
            internal static readonly Func<Vector3?> Destination;

            [EzIPC("NavReborn.Move.RemainingDistance", applyPrefix: false)]
            internal static readonly Func<float> RemainingDistance;

            [EzIPC("NavReborn.Move.GetTypedWaypoints", applyPrefix: false)]
            internal static readonly Func<List<(Vector3 Position, byte Type)>> GetTypedWaypoints;
        }

        internal static class Config
        {
            static Config()
            {
                EzIPC.Init(typeof(Config), "NavReborn");
                Debug.Assert(GetAlignCameraHeight != null);
                Debug.Assert(SetAlignCameraHeight != null);
                Debug.Assert(GetCancelOnUserInput != null);
                Debug.Assert(SetCancelOnUserInput != null);
                Debug.Assert(GetStopOnStuck != null);
                Debug.Assert(SetStopOnStuck != null);
                Debug.Assert(GetStuckTolerance != null);
                Debug.Assert(SetStuckTolerance != null);
                Debug.Assert(GetStuckTimeoutMs != null);
                Debug.Assert(SetStuckTimeoutMs != null);
                Debug.Assert(GetRetryOnStuck != null);
                Debug.Assert(SetRetryOnStuck != null);
                Debug.Assert(GetSmoothPath != null);
                Debug.Assert(SetSmoothPath != null);
                Debug.Assert(GetSmoothCornerRadius != null);
                Debug.Assert(SetSmoothCornerRadius != null);
                Debug.Assert(GetRandomnessMultiplier != null);
                Debug.Assert(SetRandomnessMultiplier != null);
                Debug.Assert(GetShowWaypoints != null);
                Debug.Assert(SetShowWaypoints != null);
                Debug.Assert(GetAutoLoad != null);
                Debug.Assert(SetAutoLoad != null);
                Debug.Assert(GetAlignCamera != null);
                Debug.Assert(SetAlignCamera != null);
                Debug.Assert(GetShowDTR != null);
                Debug.Assert(SetShowDTR != null);
            }

            [EzIPC("NavReborn.Config.GetAutoLoad", applyPrefix: false)]
            internal static readonly Func<bool> GetAutoLoad;

            [EzIPC("NavReborn.Config.SetAutoLoad", applyPrefix: false)]
            internal static readonly Action<bool> SetAutoLoad;

            [EzIPC("NavReborn.Config.GetAlignCamera", applyPrefix: false)]
            internal static readonly Func<bool> GetAlignCamera;

            [EzIPC("NavReborn.Config.SetAlignCamera", applyPrefix: false)]
            internal static readonly Action<bool> SetAlignCamera;

            [EzIPC("NavReborn.Config.GetShowDTR", applyPrefix: false)]
            internal static readonly Func<bool> GetShowDTR;

            [EzIPC("NavReborn.Config.SetShowDTR", applyPrefix: false)]
            internal static readonly Action<bool> SetShowDTR;

            [EzIPC("NavReborn.Config.GetAlignCameraHeight", applyPrefix: false)]
            internal static readonly Func<float> GetAlignCameraHeight;

            [EzIPC("NavReborn.Config.SetAlignCameraHeight", applyPrefix: false)]
            internal static readonly Action<float> SetAlignCameraHeight;

            [EzIPC("NavReborn.Config.GetCancelOnUserInput", applyPrefix: false)]
            internal static readonly Func<bool> GetCancelOnUserInput;

            [EzIPC("NavReborn.Config.SetCancelOnUserInput", applyPrefix: false)]
            internal static readonly Action<bool> SetCancelOnUserInput;

            [EzIPC("NavReborn.Config.GetStopOnStuck", applyPrefix: false)]
            internal static readonly Func<bool> GetStopOnStuck;

            [EzIPC("NavReborn.Config.SetStopOnStuck", applyPrefix: false)]
            internal static readonly Action<bool> SetStopOnStuck;

            [EzIPC("NavReborn.Config.GetStuckTolerance", applyPrefix: false)]
            internal static readonly Func<float> GetStuckTolerance;

            [EzIPC("NavReborn.Config.SetStuckTolerance", applyPrefix: false)]
            internal static readonly Action<float> SetStuckTolerance;

            [EzIPC("NavReborn.Config.GetStuckTimeoutMs", applyPrefix: false)]
            internal static readonly Func<int> GetStuckTimeoutMs;

            [EzIPC("NavReborn.Config.SetStuckTimeoutMs", applyPrefix: false)]
            internal static readonly Action<int> SetStuckTimeoutMs;

            [EzIPC("NavReborn.Config.GetRetryOnStuck", applyPrefix: false)]
            internal static readonly Func<bool> GetRetryOnStuck;

            [EzIPC("NavReborn.Config.SetRetryOnStuck", applyPrefix: false)]
            internal static readonly Action<bool> SetRetryOnStuck;

            [EzIPC("NavReborn.Config.GetSmoothPath", applyPrefix: false)]
            internal static readonly Func<bool> GetSmoothPath;

            [EzIPC("NavReborn.Config.SetSmoothPath", applyPrefix: false)]
            internal static readonly Action<bool> SetSmoothPath;

            [EzIPC("NavReborn.Config.GetSmoothCornerRadius", applyPrefix: false)]
            internal static readonly Func<float> GetSmoothCornerRadius;

            [EzIPC("NavReborn.Config.SetSmoothCornerRadius", applyPrefix: false)]
            internal static readonly Action<float> SetSmoothCornerRadius;

            [EzIPC("NavReborn.Config.GetRandomnessMultiplier", applyPrefix: false)]
            internal static readonly Func<float> GetRandomnessMultiplier;

            [EzIPC("NavReborn.Config.SetRandomnessMultiplier", applyPrefix: false)]
            internal static readonly Action<float> SetRandomnessMultiplier;

            [EzIPC("NavReborn.Config.GetShowWaypoints", applyPrefix: false)]
            internal static readonly Func<bool> GetShowWaypoints;

            [EzIPC("NavReborn.Config.SetShowWaypoints", applyPrefix: false)]
            internal static readonly Action<bool> SetShowWaypoints;
        }

        internal static class Window
        {
            static Window()
            {
                EzIPC.Init(typeof(Window), "NavReborn");
                Debug.Assert(Toggle != null);
                Debug.Assert(IsOpen != null);
                Debug.Assert(SetOpen != null);
            }

            [EzIPC("NavReborn.Window.IsOpen", applyPrefix: false)]
            internal static readonly Func<bool> IsOpen;

            [EzIPC("NavReborn.Window.SetOpen", applyPrefix: false)]
            internal static readonly Action<bool> SetOpen;

            [EzIPC("NavReborn.Window.Toggle", applyPrefix: false)]
            internal static readonly Action Toggle;
        }
    }

    internal static class MappingTheRealm
    {
        static MappingTheRealm()
        {
            EzIPC.Init(typeof(MappingTheRealm), "MappingTheRealm");
            Debug.Assert(IsReady != null);
            Debug.Assert(IsMoving != null);
            Debug.Assert(IsPathfinding != null);
            Debug.Assert(GetMeshStatus != null);
            Debug.Assert(GetJumpsEnabled != null);
            Debug.Assert(GetNearestPointOnMesh != null);
            Debug.Assert(GetFloor != null);
            Debug.Assert(CalculatePath != null);
            Debug.Assert(MoveTo != null);
            Debug.Assert(MoveAlongPath != null);
            Debug.Assert(StopAsync != null);
            Debug.Assert(Stop != null);
        }

        internal static bool Enabled
            => IPCSubscriber.IsReady("MappingTheRealm");

        [EzIPC("MappingTheRealm.IsReady", applyPrefix: false)]
        internal static readonly Func<bool> IsReady;

        [EzIPC("MappingTheRealm.IsMoving", applyPrefix: false)]
        internal static readonly Func<bool> IsMoving;

        [EzIPC("MappingTheRealm.IsPathfinding", applyPrefix: false)]
        internal static readonly Func<bool> IsPathfinding;

        [EzIPC("MappingTheRealm.GetMeshStatus", applyPrefix: false)]
        internal static readonly Func<(uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress)> GetMeshStatus;

        [EzIPC("MappingTheRealm.GetJumpsEnabled", applyPrefix: false)]
        internal static readonly Func<bool> GetJumpsEnabled;

        [EzIPC("MappingTheRealm.GetNearestPointOnMesh", applyPrefix: false)]
        internal static readonly Func<Vector3, float, float, Vector3?> GetNearestPointOnMesh;

        [EzIPC("MappingTheRealm.GetFloor", applyPrefix: false)]
        internal static readonly Func<Vector3, bool, float, Vector3?> GetFloor;

        [EzIPC("MappingTheRealm.CalculatePath", applyPrefix: false)]
        internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>> CalculatePath;

        [EzIPC("MappingTheRealm.MoveTo", applyPrefix: false)]
        internal static readonly Func<Vector3, bool, Task> MoveTo;

        [EzIPC("MappingTheRealm.MoveAlongPath", applyPrefix: false)]
        internal static readonly Func<Vector3[], bool, Task> MoveAlongPath;

        [EzIPC("MappingTheRealm.StopAsync", applyPrefix: false)]
        internal static readonly Func<Task> StopAsync;

        [EzIPC("MappingTheRealm.Stop", applyPrefix: false)]
        internal static readonly Action Stop;
    }

    internal static class VNavmesh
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
                NavigationPlugin.VNavmesh => Raw.Enabled ? NavBackend.VNavmesh : NavBackend.None,
                _ => NavReborn.Enabled ? NavBackend.NavReborn
                    : MappingTheRealm.Enabled ? NavBackend.MappingTheRealm
                    : Raw.Enabled ? NavBackend.VNavmesh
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
                case NavBackend.VNavmesh when Raw.Enabled:
                Raw.Path.Stop();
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

        internal static string ActivePluginName
            => ActiveBackend switch
            {
                NavBackend.NavReborn => "NavReborn",
                NavBackend.MappingTheRealm => "MappingTheRealm",
                NavBackend.VNavmesh => "vnavmesh",
                _ => "None",
            };

        private static class Raw
        {
            internal static bool Enabled
                => IPCSubscriber.IsReady("vnavmesh");

            internal static class Nav
            {
                static Nav()
                {
                    EzIPC.Init(typeof(Nav), "vnavmesh");
                    Debug.Assert(IsReady != null);
                    Debug.Assert(BuildProgress != null);
                    Debug.Assert(Reload != null);
                    Debug.Assert(Rebuild != null);
                    Debug.Assert(Pathfind != null);
                    Debug.Assert(PathfindWithTolerance != null);
                    Debug.Assert(PathfindCancelable != null);
                    Debug.Assert(PathfindCancelAll != null);
                    Debug.Assert(PathfindInProgress != null);
                    Debug.Assert(PathfindNumQueued != null);
                    Debug.Assert(IsAutoLoad != null);
                    Debug.Assert(SetAutoLoad != null);
                }

                [EzIPC("vnavmesh.Nav.IsReady", applyPrefix: false)]
                internal static readonly Func<bool> IsReady;

                [EzIPC("vnavmesh.Nav.BuildProgress", applyPrefix: false)]
                internal static readonly Func<float> BuildProgress;

                [EzIPC("vnavmesh.Nav.Reload", applyPrefix: false)]
                internal static readonly Func<bool> Reload;

                [EzIPC("vnavmesh.Nav.Rebuild", applyPrefix: false)]
                internal static readonly Func<bool> Rebuild;

                [EzIPC("vnavmesh.Nav.Pathfind", applyPrefix: false)]
                internal static readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Pathfind;

                [EzIPC("vnavmesh.Nav.PathfindWithTolerance", applyPrefix: false)]
                internal static readonly Func<Vector3, Vector3, bool, float, Task<List<Vector3>>> PathfindWithTolerance;

                [EzIPC("vnavmesh.Nav.PathfindCancelable", applyPrefix: false)]
                internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> PathfindCancelable;

                [EzIPC("vnavmesh.Nav.PathfindCancelAll", applyPrefix: false)]
                internal static readonly Action PathfindCancelAll;

                [EzIPC("vnavmesh.Nav.PathfindInProgress", applyPrefix: false)]
                internal static readonly Func<bool> PathfindInProgress;

                [EzIPC("vnavmesh.Nav.PathfindNumQueued", applyPrefix: false)]
                internal static readonly Func<int> PathfindNumQueued;

                [EzIPC("vnavmesh.Nav.IsAutoLoad", applyPrefix: false)]
                internal static readonly Func<bool> IsAutoLoad;

                [EzIPC("vnavmesh.Nav.SetAutoLoad", applyPrefix: false)]
                internal static readonly Action<bool> SetAutoLoad;
            }

            internal static class Query
            {
                internal static class Mesh
                {
                    static Mesh()
                    {
                        EzIPC.Init(typeof(Mesh), "vnavmesh");
                        Debug.Assert(NearestPoint != null);
                        Debug.Assert(PointOnFloor != null);
                    }

                    [EzIPC("vnavmesh.Query.Mesh.NearestPoint", applyPrefix: false)]
                    internal static readonly Func<Vector3, float, float, Vector3?> NearestPoint;

                    [EzIPC("vnavmesh.Query.Mesh.PointOnFloor", applyPrefix: false)]
                    internal static readonly Func<Vector3, bool, float, Vector3?> PointOnFloor;
                }
            }

            internal static class Path
            {
                static Path()
                {
                    EzIPC.Init(typeof(Path), "vnavmesh");
                    Debug.Assert(MoveTo != null);
                    Debug.Assert(Stop != null);
                    Debug.Assert(IsRunning != null);
                    Debug.Assert(NumWaypoints != null);
                    Debug.Assert(ListWaypoints != null);
                    Debug.Assert(GetMovementAllowed != null);
                    Debug.Assert(SetMovementAllowed != null);
                    Debug.Assert(GetAlignCamera != null);
                    Debug.Assert(SetAlignCamera != null);
                    Debug.Assert(GetTolerance != null);
                    Debug.Assert(SetTolerance != null);
                }

                [EzIPC("vnavmesh.Path.MoveTo", applyPrefix: false)]
                internal static readonly Action<List<Vector3>, bool> MoveTo;

                [EzIPC("vnavmesh.Path.Stop", applyPrefix: false)]
                internal static readonly Action Stop;

                [EzIPC("vnavmesh.Path.IsRunning", applyPrefix: false)]
                internal static readonly Func<bool> IsRunning;

                [EzIPC("vnavmesh.Path.NumWaypoints", applyPrefix: false)]
                internal static readonly Func<int> NumWaypoints;

                [EzIPC("vnavmesh.Path.ListWaypoints", applyPrefix: false)]
                internal static readonly Func<List<Vector3>> ListWaypoints;

                [EzIPC("vnavmesh.Path.GetMovementAllowed", applyPrefix: false)]
                internal static readonly Func<bool> GetMovementAllowed;

                [EzIPC("vnavmesh.Path.SetMovementAllowed", applyPrefix: false)]
                internal static readonly Action<bool> SetMovementAllowed;

                [EzIPC("vnavmesh.Path.GetAlignCamera", applyPrefix: false)]
                internal static readonly Func<bool> GetAlignCamera;

                [EzIPC("vnavmesh.Path.SetAlignCamera", applyPrefix: false)]
                internal static readonly Action<bool> SetAlignCamera;

                [EzIPC("vnavmesh.Path.GetTolerance", applyPrefix: false)]
                internal static readonly Func<float> GetTolerance;

                [EzIPC("vnavmesh.Path.SetTolerance", applyPrefix: false)]
                internal static readonly Action<float> SetTolerance;
            }

            internal static class SimpleMove
            {
                static SimpleMove()
                {
                    EzIPC.Init(typeof(SimpleMove), "vnavmesh");
                    Debug.Assert(PathfindAndMoveTo != null);
                    Debug.Assert(PathfindAndMoveCloseTo != null);
                    Debug.Assert(PathfindInProgress != null);
                }

                [EzIPC("vnavmesh.SimpleMove.PathfindAndMoveTo", applyPrefix: false)]
                internal static readonly Func<Vector3, bool, bool> PathfindAndMoveTo;

                [EzIPC("vnavmesh.SimpleMove.PathfindAndMoveCloseTo", applyPrefix: false)]
                internal static readonly Func<Vector3, bool, float, bool> PathfindAndMoveCloseTo;

                [EzIPC("vnavmesh.SimpleMove.PathfindInProgress", applyPrefix: false)]
                internal static readonly Func<bool> PathfindInProgress;
            }

            internal static class Window
            {
                static Window()
                {
                    EzIPC.Init(typeof(Window), "vnavmesh");
                    Debug.Assert(IsOpen != null);
                    Debug.Assert(SetOpen != null);
                }

                [EzIPC("vnavmesh.Window.IsOpen", applyPrefix: false)]
                internal static readonly Func<bool> IsOpen;

                [EzIPC("vnavmesh.Window.SetOpen", applyPrefix: false)]
                internal static readonly Action<bool> SetOpen;
            }

            internal static class DTR
            {
                static DTR()
                {
                    EzIPC.Init(typeof(DTR), "vnavmesh");
                    Debug.Assert(IsShown != null);
                    Debug.Assert(SetShown != null);
                }

                [EzIPC("vnavmesh.DTR.IsShown", applyPrefix: false)]
                internal static readonly Func<bool> IsShown;

                [EzIPC("vnavmesh.DTR.SetShown", applyPrefix: false)]
                internal static readonly Action<bool> SetShown;
            }
        }

        internal static class Nav
        {
            internal static readonly Func<bool> IsReady = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Mesh.IsReady(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsReady(),
                NavBackend.VNavmesh => Raw.Nav.IsReady(),
                _ => false,
            };

            internal static readonly Func<float> BuildProgress = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Mesh.BuildProgress(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.BuildProgress(),
                NavBackend.VNavmesh => Raw.Nav.BuildProgress(),
                _ => -1f,
            };

            internal static readonly Func<bool> Reload = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Mesh.Reload(),
                NavBackend.VNavmesh => Raw.Nav.Reload(),
                _ => false,
            };

            internal static readonly Func<bool> Rebuild = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Mesh.Rebuild(),
                NavBackend.VNavmesh => Raw.Nav.Rebuild(),
                _ => false,
            };

            internal static readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Pathfind = (from, to, fly) => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Pathfind.Compute(from, to, fly),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, CancellationToken.None),
                NavBackend.VNavmesh => Raw.Nav.Pathfind(from, to, fly),
                _ => Task.FromResult(new List<Vector3>()),
            };

            internal static readonly Func<Vector3, Vector3, bool, float, Task<List<Vector3>>> PathfindWithTolerance = (from, to, fly, range) => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Pathfind.ComputeInRange(from, to, fly, range),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, CancellationToken.None),
                NavBackend.VNavmesh => Raw.Nav.PathfindWithTolerance(from, to, fly, range),
                _ => Task.FromResult(new List<Vector3>()),
            };

            internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> PathfindCancelable = (from, to, fly, cancel) => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Pathfind.ComputeCancelable(from, to, fly, cancel),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, cancel),
                NavBackend.VNavmesh => Raw.Nav.PathfindCancelable(from, to, fly, cancel),
                _ => Task.FromResult(new List<Vector3>()),
            };

            internal static readonly Action PathfindCancelAll = () =>
            {
                switch (ActiveBackend)
                {
                    case NavBackend.NavReborn:
                    NavReborn.Pathfind.CancelAll();
                    break;
                    case NavBackend.VNavmesh:
                    Raw.Nav.PathfindCancelAll();
                    break;
                }
            };

            internal static readonly Func<bool> PathfindInProgress = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Pathfind.IsInProgress(),
                NavBackend.MappingTheRealm => MappingTheRealm.IsPathfinding(),
                NavBackend.VNavmesh => Raw.Nav.PathfindInProgress(),
                _ => false,
            };

            internal static readonly Func<int> PathfindNumQueued = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Pathfind.QueuedCount(),
                NavBackend.VNavmesh => Raw.Nav.PathfindNumQueued(),
                _ => 0,
            };

            internal static readonly Func<bool> IsAutoLoad = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Config.GetAutoLoad(),
                NavBackend.VNavmesh => Raw.Nav.IsAutoLoad(),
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
                    Raw.Nav.SetAutoLoad(value);
                    break;
                }
            };
        }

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
                    NavBackend.VNavmesh => Raw.Query.Mesh.NearestPoint(point, halfExtentXZ, halfExtentY),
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
                    NavBackend.VNavmesh => Raw.Query.Mesh.PointOnFloor(point, allowUnreachable, halfExtentXZ),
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
                    Raw.Path.MoveTo(waypoints, fly);
                    break;
                }
            };

            internal static readonly Action Stop = () =>
            {
                Volatile.Write(ref _movingBackend, (int)NavBackend.None);
                StopBackend(ActiveBackend);
            };

            internal static readonly Func<bool> IsRunning = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.IsFollowing(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsRunning(),
                NavBackend.VNavmesh => Raw.Path.IsRunning(),
                _ => false,
            };

            internal static readonly Func<int> NumWaypoints = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.WaypointCount(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.NumWaypoints(),
                NavBackend.VNavmesh => Raw.Path.NumWaypoints(),
                _ => 0,
            };

            internal static readonly Func<List<Vector3>> ListWaypoints = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.GetWaypoints(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.ListWaypoints(),
                NavBackend.VNavmesh => Raw.Path.ListWaypoints(),
                _ => [],
            };

            internal static readonly Func<bool> GetMovementAllowed = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.GetMovementAllowed(),
                NavBackend.MappingTheRealm => true,
                NavBackend.VNavmesh => Raw.Path.GetMovementAllowed(),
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
                    Raw.Path.SetMovementAllowed(value);
                    break;
                }
            };

            internal static readonly Func<bool> GetAlignCamera = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Config.GetAlignCamera(),
                NavBackend.VNavmesh => Raw.Path.GetAlignCamera(),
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
                    Raw.Path.SetAlignCamera(value);
                    break;
                }
            };

            internal static readonly Func<float> GetTolerance = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.GetWaypointTolerance(),
                NavBackend.VNavmesh => Raw.Path.GetTolerance(),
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
                    Raw.Path.SetTolerance(value);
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
                NavBackend.VNavmesh => Raw.SimpleMove.PathfindAndMoveTo(destination, fly),
                _ => false,
            };

            internal static readonly Func<Vector3, bool, float, bool> PathfindAndMoveCloseTo = (destination, fly, range) => BeginMoving() switch
            {
                NavBackend.NavReborn => NavReborn.Move.ToInRange(destination, fly, range),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.MoveTo(destination, fly),
                NavBackend.VNavmesh => Raw.SimpleMove.PathfindAndMoveCloseTo(destination, fly, range),
                _ => false,
            };

            internal static readonly Func<bool> PathfindInProgress = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Move.IsPathfinding(),
                NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsPlanning(),
                NavBackend.VNavmesh => Raw.SimpleMove.PathfindInProgress(),
                _ => false,
            };
        }

        internal static class Window
        {
            internal static readonly Func<bool> IsOpen = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Window.IsOpen(),
                NavBackend.VNavmesh => Raw.Window.IsOpen(),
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
                    Raw.Window.SetOpen(value);
                    break;
                }
            };
        }

        internal static class DTR
        {
            internal static readonly Func<bool> IsShown = () => ActiveBackend switch
            {
                NavBackend.NavReborn => NavReborn.Config.GetShowDTR(),
                NavBackend.VNavmesh => Raw.DTR.IsShown(),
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
                    Raw.DTR.SetShown(value);
                    break;
                }
            };
        }
    }

    internal static class Lifestream
    {
        static Lifestream()
        {
            EzIPC.Init(typeof(Lifestream), "Lifestream");
            Debug.Assert(ExecuteCommand != null);
            Debug.Assert(IsBusy != null);
            Debug.Assert(Abort != null);
            Debug.Assert(AethernetTeleport != null);
            Debug.Assert(ChangeCharacter != null);
        }

        internal static bool Enabled
            => IPCSubscriber.IsReady("Lifestream");

        [EzIPC("Lifestream.ExecuteCommand", applyPrefix: false)]
        internal static readonly Action<string> ExecuteCommand;

        [EzIPC("Lifestream.IsBusy", applyPrefix: false)]
        internal static readonly Func<bool> IsBusy;

        [EzIPC("Lifestream.Abort", applyPrefix: false)]
        internal static readonly Action Abort;

        [EzIPC("Lifestream.AethernetTeleport", applyPrefix: false)]
        internal static readonly Func<string, bool> AethernetTeleport;

        [EzIPC("Lifestream.AethernetTeleportToFirmament", applyPrefix: false)]
        internal static readonly Func<bool>? AethernetTeleportToFirmament;

        [EzIPC("Lifestream.GetActiveAetheryte", applyPrefix: false)]
        internal static readonly Func<uint>? GetActiveAetheryte;

        [EzIPC("Lifestream.GetActiveCustomAetheryte", applyPrefix: false)]
        internal static readonly Func<uint>? GetActiveCustomAetheryte;

        [EzIPC("Lifestream.GetActiveResidentialAetheryte", applyPrefix: false)]
        internal static readonly Func<uint>? GetActiveResidentialAetheryte;

        [EzIPC("Lifestream.ChangeCharacter", applyPrefix: false)]
        internal static readonly Func<string, string, int> ChangeCharacter;

        internal static uint ActiveAetheryteId
            => GetActiveAetheryte?.Invoke() ?? 0;

        internal static uint ActiveCustomAetheryteId
            => GetActiveCustomAetheryte?.Invoke() ?? 0;

        internal static uint ActiveResidentialAetheryteId
            => GetActiveResidentialAetheryte?.Invoke() ?? 0;

        internal static bool SupportsFirmamentTeleport
            => Enabled && AethernetTeleportToFirmament != null;

        internal static bool TryEnterFirmament()
            => AethernetTeleportToFirmament?.Invoke() ?? false;
    }

    internal static class YesAlready
    {
        private static bool _locked = false;
        internal static void Lock()
        {
            if (!_locked && Dalamud.PluginInterface.TryGetData<HashSet<string>>("YesAlready.StopRequests", out var stopRequests))
            {
                stopRequests.Add(Dalamud.PluginInterface.InternalName);
                _locked = true;
            }
        }
        internal static void Unlock()
        {
            if (_locked && Dalamud.PluginInterface.TryGetData<HashSet<string>>("YesAlready.StopRequests", out var stopRequests))
            {
                stopRequests.Remove(Dalamud.PluginInterface.InternalName);
                _locked = false;
            }
        }
    }

    internal static class PandorasBox
    {
        private const string AutoInteractGatheringFeature = "AutoInteractGathering";
        private static bool _autoInteractGatheringDisabled;

        internal static bool Enabled
            => IPCSubscriber.IsReady("PandorasBox");

        internal static void DisableAutoInteractGathering()
        {
            if (_autoInteractGatheringDisabled || !Enabled)
            {
                return;
            }

            try
            {
                var state = Dalamud.PluginInterface.GetIpcSubscriber<string, bool?>("PandorasBox.GetFeatureEnabledInternal")
                    .InvokeFunc(AutoInteractGatheringFeature);
                if (state != true)
                {
                    return;
                }

                Dalamud.PluginInterface.GetIpcSubscriber<string, bool, object>("PandorasBox.SetFeatureEnabledInternal")
                    .InvokeAction(AutoInteractGatheringFeature, false);
                _autoInteractGatheringDisabled = true;
                GatherBuddy.Log.Information("[PandorasBox] Disabled Auto-interact with Gathering Nodes while auto-gather is running");
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"[PandorasBox] Failed to disable Auto-interact with Gathering Nodes: {e.Message}");
            }
        }

        internal static void RestoreAutoInteractGathering()
        {
            if (!_autoInteractGatheringDisabled)
            {
                return;
            }

            _autoInteractGatheringDisabled = false;
            if (!Enabled)
            {
                return;
            }

            try
            {
                Dalamud.PluginInterface.GetIpcSubscriber<string, bool, object>("PandorasBox.SetFeatureEnabledInternal")
                    .InvokeAction(AutoInteractGatheringFeature, true);
                GatherBuddy.Log.Information("[PandorasBox] Restored Auto-interact with Gathering Nodes");
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"[PandorasBox] Failed to restore Auto-interact with Gathering Nodes: {e.Message}");
            }
        }
    }

    internal static class AllaganTools
    {
        static AllaganTools()
        {
            EzIPC.Init(typeof(AllaganTools), "AllaganTools");
            Debug.Assert(ItemCountOwned != null);
            Debug.Assert(ItemCount != null);
            Debug.Assert(ItemCountHQ != null);
            Debug.Assert(GetCharactersOwnedByActive != null);
            Debug.Assert(IsInitialized != null);
        }

        internal static bool Enabled => IPCSubscriber.IsReady("InventoryTools");

        [EzIPC("AllaganTools.ItemCountOwned", applyPrefix: false)]
        internal static readonly Func<uint, bool, uint[], uint> ItemCountOwned;

        [EzIPC("AllaganTools.ItemCount", applyPrefix: false)]
        internal static readonly Func<uint, ulong, uint, uint> ItemCount;

        [EzIPC("AllaganTools.ItemCountHQ", applyPrefix: false)]
        internal static readonly Func<uint, ulong, uint, uint> ItemCountHQ;

        [EzIPC("AllaganTools.GetCharactersOwnedByActive", applyPrefix: false)]
        internal static readonly Func<bool, HashSet<ulong>> GetCharactersOwnedByActive;

        [EzIPC("AllaganTools.IsInitialized", applyPrefix: false)]
        internal static readonly Func<bool> IsInitialized;
    }

    internal static class AutoHook
    {
        static AutoHook()
        {
            EzIPC.Init(typeof(AutoHook), "AutoHook");
            Debug.Assert(GetPluginState != null);
            Debug.Assert(GetAutoStartFishing != null);
            Debug.Assert(SetPluginState != null);
            Debug.Assert(SetAutoStartFishing != null);
            Debug.Assert(SetAutoGigState != null);
            Debug.Assert(CreateAndSelectAnonymousPreset != null);
            Debug.Assert(ImportAndSelectPreset != null);
            Debug.Assert(SetPreset != null);
            Debug.Assert(DeleteSelectedPreset != null);
            Debug.Assert(StartFishing != null);
        }

        internal static bool Enabled => IPCSubscriber.IsReady("AutoHook");

        [EzIPC("AutoHook.GetPluginState", applyPrefix: false)]
        internal static readonly Func<bool> GetPluginState;

        [EzIPC("AutoHook.GetAutoStartFishing", applyPrefix: false)]
        internal static readonly Func<bool> GetAutoStartFishing;

        [EzIPC("AutoHook.SetPluginState", applyPrefix: false)]
        internal static readonly Action<bool> SetPluginState;

        [EzIPC("AutoHook.SetAutoStartFishing", applyPrefix: false)]
        internal static readonly Action<bool> SetAutoStartFishing;

        [EzIPC("AutoHook.SetAutoGigState", applyPrefix: false)]
        internal static readonly Action<bool> SetAutoGigState;

        [EzIPC("AutoHook.CreateAndSelectAnonymousPreset", applyPrefix: false)]
        internal static readonly Action<string> CreateAndSelectAnonymousPreset;

        [EzIPC("AutoHook.ImportAndSelectPreset", applyPrefix: false)]
        internal static readonly Action<string> ImportAndSelectPreset;

        [EzIPC("AutoHook.SetPreset", applyPrefix: false)]
        internal static readonly Action<string> SetPreset;

        [EzIPC("AutoHook.DeleteSelectedPreset", applyPrefix: false)]
        internal static readonly Action DeleteSelectedPreset;

        [EzIPC("AutoHook.StartFishing", applyPrefix: false)]
        internal static readonly Action StartFishing;
    }

    internal static class AutoRetainer
    {
        public class OfflineRetainerData
        {
            public string Name { get; set; } = string.Empty;
            public uint VentureEndsAt { get; set; }
            public bool HasVenture { get; set; }
        }

        public class OfflineCharacterData
        {
            public ulong CID { get; set; }
            public string Name { get; set; } = string.Empty;
            public string World { get; set; } = string.Empty;
            public bool Enabled { get; set; }
            public List<OfflineRetainerData> RetainerData { get; set; } = [];
        }

        private static readonly EzIPCDisposalToken[] _disposalTokens = EzIPC.Init(typeof(AutoRetainer), "AutoRetainer.PluginState", SafeWrapper.IPCException);

        static AutoRetainer()
        {
            Debug.Assert(IsBusy != null);
            Debug.Assert(GetEnabledRetainers != null);
            Debug.Assert(AbortAllTasks != null);
            Debug.Assert(DisableAllFunctions != null);
            Debug.Assert(EnableMultiMode != null);
            Debug.Assert(GetOfflineCharacterData != null);
        }

        internal static bool IsEnabled => IPCSubscriber.IsReady("AutoRetainer");

        [EzIPC] internal static readonly Func<bool> IsBusy;
        [EzIPC] internal static readonly Func<Dictionary<ulong, HashSet<string>>> GetEnabledRetainers;
        [EzIPC] internal static readonly Action AbortAllTasks;
        [EzIPC] internal static readonly Action DisableAllFunctions;
        [EzIPC] internal static readonly Action EnableMultiMode;
        [EzIPC("AutoRetainer.GetOfflineCharacterData", applyPrefix: false)] internal static readonly Func<ulong, OfflineCharacterData> GetOfflineCharacterData;
    }
}
