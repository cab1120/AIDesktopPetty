using UnityEngine;
using UnityEngine.AI;

namespace Sakuramachi.Town
{
    /// <summary>Queries and constrains motion. Only NpcRootMotion moves the character.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(NavMeshAgent))]
    public sealed class NpcNavigation : MonoBehaviour, INpcPathQuery
    {
        // The root is on the ground. Allow for voxel height error and low curbs,
        // but never project an arbitrary world point to the floor above/below it.
        const float FloorTolerance = .22f;
        const float FootClearance = .12f;
        const float SurfaceEpsilon = .002f;

        NavMeshAgent agent;
        NavMeshPath probe;
        Vector3[] scratch = new Vector3[32];
        Vector3[] corners = new Vector3[32];
        readonly Collider[] overlaps = new Collider[16];
        readonly RaycastHit[] hits = new RaycastHit[16];
        int count, corner, startedFrame, refreshedFrame;
        float tolerance;
        bool advancing;

        public bool Ready => isActiveAndEnabled && agent && agent.isActiveAndEnabled &&
            agent.isOnNavMesh && !agent.isOnOffMeshLink;

        public bool HasRoute => count != 0;

        // During a stop, the agent can finish the final segment before the
        // animation does. Character and agent can then disagree on direction.
        internal bool ReachedStopPlane
        {
            get
            {
                if (!HasRoute || corner != count - 1 || agent.pathPending) return false;
                Vector3 left = Flat(corners[corner] - transform.position);
                return left.sqrMagnitude <= SurfaceEpsilon * SurfaceEpsilon ||
                    (left.sqrMagnitude <= tolerance * tolerance &&
                     (!agent.hasPath || Vector3.Dot(transform.forward, left) <= 0));
            }
        }
        // The agent simulates before Animator evaluation. During a long frame
        // it can consume the last few centimetres and clear its own path.
        // Re-query only a confirmed arrival by the agent, never a reset mid-path.
        internal bool CheckFinalSegment()
        {
            if (!InvalidPath) return true;
            if (!Ready || !advancing || count < 2 || corner != count - 1 ||
                agent.pathPending || agent.hasPath || agent.isPathStale) return false;
            Vector3 end = corners[corner];
            float gap = Distance(transform.position, end);
            if (gap <= tolerance || gap > .6f || Distance(agent.nextPosition, end) > .015f ||
                Mathf.Abs(agent.nextPosition.y - end.y) > FloorTolerance ||
                !ClearCorridor(transform.position, end)) return false;
            // Restore the same route at the actual feet. This is a new path,
            // so do not reuse the cleared agent's zero steering sample.
            if (!Route(end, tolerance)) return false;
            startedFrame = Time.frameCount;
            return true;
        }

        public bool InvalidPath
        {
            get
            {
                if (!HasRoute) return false;
                if (!Ready) return true;
                if (count == 1 || agent.pathPending) return false;
                if (agent.isPathStale) return true;
                if (agent.hasPath) return agent.pathStatus != NavMeshPathStatus.PathComplete;
                // Unity can clear a finished path before the final stop pose.
                return Distance(transform.position, corners[count - 1]) > tolerance;
            }
        }

        NavMeshQueryFilter Filter => new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID, areaMask = agent.areaMask
        };

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.updatePosition = false;
            agent.updateRotation = false;
            agent.updateUpAxis = false;
            agent.autoTraverseOffMeshLink = false;
            agent.autoRepath = false;
            agent.autoBraking = false;
            agent.stoppingDistance = 0;
            probe = new NavMeshPath();
        }

        void OnDisable() => Stop();

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        static float Distance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;

        bool Project(Vector3 point, float horizontalLimit, out Vector3 ground)
        {
            bool found = NavMesh.SamplePosition(point, out var hit, FloorTolerance, Filter);
            ground = hit.position;
            return found && Mathf.Abs(ground.y - point.y) <= FloorTolerance &&
                Distance(ground, point) <= horizontalLimit;
        }

        // Queries must not replace an active agent path or mutate its corner list.
        bool TryPath(Vector3 target, float accuracy, out int size)
        {
            size = 0;
            if (!Ready || !Finite(target) || !Finite(accuracy) || accuracy < 0 ||
                !Project(transform.position, SurfaceEpsilon, out var start) ||
                !Project(target, accuracy, out var end) || !Clear(end)) return false;

            if (Distance(start, target) <= accuracy && Mathf.Abs(start.y - target.y) <= FloorTolerance &&
                !NavMesh.Raycast(start, end, out _, Filter))
            {
                scratch[0] = end;
                size = 1;
                return true;
            }
            return NavMesh.CalculatePath(start, end, Filter, probe) &&
                ReadCompletePath(target, accuracy, out size);
        }

        bool ReadCompletePath(Vector3 target, float accuracy, out int size)
        {
            size = 0;
            if (probe.status != NavMeshPathStatus.PathComplete) return false;
            size = probe.GetCornersNonAlloc(scratch);
            if (size >= scratch.Length)
            {
                scratch = probe.corners;
                size = scratch.Length;
            }
            return size >= 2 && Distance(scratch[size - 1], target) <= accuracy &&
                Mathf.Abs(scratch[size - 1].y - target.y) <= FloorTolerance;
        }

        public bool CanReach(Vector3 target, float tolerance) => TryPath(target, tolerance, out _);

        // A prospective rendezvous must leave a corridor around the Walker.
        // Scratch queries leave the current agent route and its steering untouched.
        public bool Candidate(Vector3 point, Vector3 player, out Vector3 ground, out float length)
        {
            length=0;
            ground=default;
            if(!Ready || !Project(point,.10f,out ground) ||
                !TryPath(ground,.1f,out int n))return false;
            Vector3 a=transform.position;
            for(int i=0;i<n;i++)
            {
                Vector3 d=Flat(scratch[i]-a);
                float t=Mathf.Clamp01(Vector3.Dot(Flat(player-a),d)/Mathf.Max(1e-6f,d.sqrMagnitude));
                if(Distance(a+t*d,player)<.64f && Mathf.Abs(a.y-player.y)<.8f)return false;
                length+=d.magnitude;
                a=scratch[i];
            }
            return true;
        }

        bool InstallPath(Vector3 target, float accuracy, ref int size)
        {
            if (agent.SetPath(probe)) return true;

            // At a polygon boundary the sampled start and the agent can belong to
            // different polygons despite matching coordinates. Retry once from
            // the synced agent, keeping the same projected goal and tolerances.
            if (!Ready || Distance(agent.nextPosition, transform.position) > SurfaceEpsilon ||
                Mathf.Abs(agent.nextPosition.y - transform.position.y) > FloorTolerance)
                return false;
            Vector3 end = scratch[size - 1];
            return agent.CalculatePath(end, probe) && ReadCompletePath(target, accuracy, out size) &&
                agent.SetPath(probe);
        }

        public bool Route(Vector3 target, float tolerance)
        {
            if (!TryPath(target, tolerance, out int size))
            {
                Stop();
                return false;
            }
            Sync();
            if (size == 1) Stop();
            else if (!InstallPath(target, tolerance, ref size))
            {
                Stop();
                return false;
            }
            if (corners.Length < size) corners = new Vector3[size];
            System.Array.Copy(scratch, corners, size);
            count = size;
            corner = size == 1 ? 0 : 1;
            this.tolerance = tolerance;
            PauseAgent(!advancing);
            return true;
        }

        void PauseAgent(bool pause)
        {
            if (agent.isStopped != pause) agent.isStopped = pause;
            // No root-motion callback will sync a stationary pose. Discard any
            // lead from the agent's simulation tick before it becomes a hold.
            if (pause && !agent.isOnOffMeshLink) agent.nextPosition = transform.position;
        }

        public void Stop()
        {
            advancing = false;
            count = 0;
            if (!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
            PauseAgent(true);
            // ResetPath implicitly traverses a link, which is never allowed here.
            if (!agent.isOnOffMeshLink) agent.ResetPath();
        }

        public void SetSpeed(float speed)
        {
            if (!Ready) return;
            bool move = count > 1 && !InvalidPath && Finite(speed) && speed > 0;
            if (move && !advancing) startedFrame = Time.frameCount;
            advancing = move;
            PauseAgent(!move);
            if (move)
            {
                // Keep the simulated agent from finishing a frame ahead of the feet.
                agent.speed = Mathf.Min(speed, Remaining / Mathf.Max(2 * Time.deltaTime, .02f));
            }
        }

        // Use the live corner for anticipation and the actual root for distance.
        // Never integrate nextPosition drift as a debt to be paid on a later step.
        Vector3 NextCorner()
        {
            if (count < 2 || !Ready || !agent.hasPath || agent.pathPending) return corners[corner];
            Vector3 next = agent.steeringTarget;
            for (int i = corner; i < count; ++i)
            {
                if (Distance(next, corners[i]) > .02f) continue;
                corner = i;
                return next;
            }
            // The agent can simplify its corridor after a turn. Its next corner may
            // no longer be one of the original path's vertices. Never measure back
            // to a vertex behind the character while following a different corridor.
            if(refreshedFrame!=Time.frameCount)
            {
                refreshedFrame=Time.frameCount;
                var live=agent.path;
                int n=live.GetCornersNonAlloc(scratch);
                if(n>=scratch.Length){scratch=live.corners;n=scratch.Length;}
                if(n>=2 && Distance(scratch[n-1],corners[count-1])<=.05f)
                {
                    if(corners.Length<n)corners=new Vector3[n];
                    System.Array.Copy(scratch,corners,n);
                    count=n;
                    corner=1;
                }
            }
            return next;
        }

        public float CornerDistance => HasRoute ? Distance(transform.position, NextCorner()) : 0;

        public float LimitAhead(float target)
        {
            if(!HasRoute)return 0;
            var previous=transform.position;
            var at=NextCorner();
            float distance=Distance(previous,at);
            // Recast can represent one sharp bend by several very short edges.
            // Budget the change in direction across the whole cluster.
            for(int i=corner;i<count-1 && distance<5;i++)
            {
                int last=i+1;
                while(last<count-1 && Distance(at,corners[last])<.7f)last++;
                float angle=Vector3.Angle(Flat(at-previous),Flat(corners[last]-at));
                target=NpcGaitPlanner.CornerLimit(target,angle,distance);
                previous=at;at=corners[i+1];distance+=Distance(previous,at);
            }
            return target;
        }

        public float Remaining
        {
            get
            {
                float length = CornerDistance;
                for (int i = corner + 1; i < count; ++i)
                    length += Distance(corners[i - 1], corners[i]);
                if(count>1 && Ready && agent.hasPath && !agent.pathPending)
                {
                    float live=agent.remainingDistance;
                    if(Finite(live) && live>0 && Mathf.Abs(length-live)>.35f)
                        return Mathf.Max(live,Distance(transform.position,corners[count-1]));
                }
                return length;
            }
        }

        public float CornerAngle
        {
            get
            {
                if (!HasRoute) return 0;
                Vector3 next = NextCorner();
                return corner + 1 < count ? Vector3.Angle(Flat(next - transform.position),
                    Flat(corners[corner + 1] - next)) : 0;
            }
        }

        public Vector3 Steering
        {
            get
            {
                if (!HasRoute || InvalidPath || agent.pathPending) return Vector3.zero;
                // Before the first simulation tick, and while turning in place,
                // there is no avoidance sample. Once moving, zero means stop.
                if (!advancing || startedFrame == Time.frameCount)
                    return Flat(NextCorner() - transform.position).normalized;
                return Flat(agent.desiredVelocity).normalized;
            }
        }

        void Capsule(Vector3 root, out Vector3 bottom, out Vector3 top)
        {
            float radius = agent.radius;
            float head = Mathf.Max(radius, agent.height - radius);
            bottom = root + Vector3.up * Mathf.Min(head, radius + FootClearance);
            top = root + Vector3.up * head;
        }

        bool Clear(Vector3 root)
        {
            Capsule(root, out var bottom, out var top);
            int n = Physics.OverlapCapsuleNonAlloc(bottom, top, agent.radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == overlaps.Length) return false;
            for (int i = 0; i < n; ++i)
                if (!overlaps[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        public bool ClearCorridor(Vector3 a, Vector3 b)
        {
            if(!Ready || !Project(a,.05f,out var from) || !Project(b,.05f,out var to) ||
               NavMesh.Raycast(from,to,out _,Filter))return false;
            // The deck rises above both approaches. Sweep each portion at local height.
            int n=Mathf.CeilToInt(Distance(from,to)/.35f);
            var previous=from;
            for(int i=0;i<=n;i++)
            {
                if(!Project(Vector3.Lerp(from,to,(float)i/Mathf.Max(1,n)),.03f,out var p) ||
                   !Clear(p) || !ClearSweep(previous,p-previous))return false;
                previous=p;
            }
            return true;
        }

        bool SafeStep(Vector3 start, Vector3 step, out Vector3 delta)
        {
            delta = Vector3.zero;
            if (!Project(start + step, SurfaceEpsilon, out var end) ||
                NavMesh.Raycast(start, end, out _, Filter) || !Clear(end)) return false;
            Vector3 movement = end - transform.position;
            if(!ClearSweep(transform.position,movement))return false;
            delta=movement;
            return true;
        }

        bool ClearSweep(Vector3 origin, Vector3 movement)
        {
            if (movement.sqrMagnitude < 1e-10f) return true;
            Capsule(origin, out var bottom, out var top);
            int n = Physics.CapsuleCastNonAlloc(bottom, top, agent.radius, movement.normalized,
                hits, movement.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == hits.Length) return false;
            for (int i = 0; i < n; ++i)
                if (!hits[i].collider.transform.IsChildOf(transform)) return false;
            return true;
        }

        public Vector3 Constrain(Vector3 worldDelta)
        {
            Vector3 step = Flat(worldDelta);
            if (!Ready || InvalidPath || !Finite(step) || step.sqrMagnitude < 1e-10f ||
                (advancing && Steering == Vector3.zero) ||
                !Project(transform.position, SurfaceEpsilon, out var start)) return Vector3.zero;
            if (SafeStep(start, step, out var delta)) return delta;

            // A turn can point across the inside of a convex corner even on a
            // complete path. Clip only the component entering the NavMesh edge.
            // The tangent comes from this stride, never from a future waypoint.
            if (NavMesh.Raycast(start, start + step, out var edge, Filter))
            {
                Vector3 normal = Flat(edge.normal).normalized;
                float inward = Vector3.Dot(step, normal);
                if (inward < 0)
                {
                    float room = Mathf.Max(0, Vector3.Dot(start - edge.position, normal) - SurfaceEpsilon);
                    Vector3 clipped = step - normal * Mathf.Min(0, inward + room);
                    // Check the *straight* segment actually committed by the motor.
                    // A second edge or a solid still blocks it. Never step past a wall.
                    if (clipped.sqrMagnitude > 1e-10f && SafeStep(start, clipped, out delta) &&
                        Flat(delta).sqrMagnitude <= step.sqrMagnitude && Vector3.Dot(delta, step) > 0)
                        return delta;
                }
            }

            // A solid or a second boundary only permits a safe prefix. No debt.
            float low = 0, high = 1;
            Vector3 best = Vector3.zero;
            for (int i = 0; i < 7; ++i)
            {
                float mid = (low + high) * .5f;
                if (SafeStep(start, step * mid, out delta))
                {
                    low = mid;
                    best = delta;
                }
                else high = mid;
            }
            return best;
        }

        public void Sync()
        {
            if (!Ready) return;
            agent.nextPosition = transform.position;
            if (!advancing || count < 2 || corner != count - 1) return;

            // Unity simulates the agent before the next root-motion sample. A long
            // frame can otherwise finish the agent's path while the feet still have
            // a stop clip to play. Limit only the agent, never the animated stride.
            float remaining = Distance(transform.position, corners[corner]);
            float horizon = Mathf.Max(.02f, 1.5f * Time.maximumDeltaTime);
            agent.speed = Mathf.Min(agent.speed, remaining / horizon);
        }
    }
}
