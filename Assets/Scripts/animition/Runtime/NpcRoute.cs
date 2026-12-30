using UnityEngine;
using static Sakuramachi.Town.NpcGaitPlanner;

namespace Sakuramachi.Town
{
    internal enum Transit { None, Approach, Wait, Exit }
    internal enum RouteAction { Wait, BeginCrossing, Walk, Cleared, StopBeforeEntry, NoPath, DeferNoPath, Unsafe }

    // Keep the requested destination separate from a ramp waypoint or a wait line.
    // This object can change the active route, but cannot move the actor or finish a request.
    internal sealed class NpcRoute
    {
        readonly NpcNavigation nav;
        readonly Transform actor;
        internal INpcCrossing Gate { get; set; }
        internal Transit Stage { get; private set; }
        internal Vector3 Goal { get; private set; }
        internal Vector3 Destination { get; private set; }
        internal bool Guided => guide >= 0;
        internal bool Locked => Stage == Transit.Exit && Hazard(actor.position);
        internal float ExitAngle => Vector3.SignedAngle(actor.forward, Flat(exit - actor.position), Vector3.up);

        Vector3 exit, routeOrigin;
        int guide = -1;
        bool entered;
        float crossingNoProgress, lastRemaining;

        internal NpcRoute(NpcNavigation navigation)
        {
            nav = navigation;
            actor = nav.transform;
        }

        internal bool Hazard(Vector3 point) => Gate != null && Gate.IsHazard(point);
        internal bool AtGoal(float accuracy) => Distance(actor.position, Goal) <= accuracy &&
            Mathf.Abs(actor.position.y - Goal.y) < .22f;

        internal void Stop()
        {
            nav.Stop();
            Stage = Transit.None;
            guide = -1;
            entered = false;
            Goal = actor.position;
        }

        internal void AbandonCrossing() => Stage = Transit.None;
        internal void WaitAtLine() => Stage = Transit.Wait;
        internal void NotifyCommit()
        {
            if (Locked) entered = true;
        }

        internal bool NextSegment(float accuracy, bool first = false)
        {
            if (first) { routeOrigin = actor.position; guide = 0; }
            if (Gate != null && Gate.Landing(routeOrigin, Goal, guide, out var waypoint))
            {
                guide++;
                return nav.Route(waypoint, .08f);
            }
            guide = -1;
            return nav.Route(Goal, accuracy);
        }

        internal bool SetRoute(Vector3 target, float accuracy)
        {
            Destination = target;
            Stage = Transit.None;
            if (Hazard(target) || Hazard(actor.position)) return false;
            if (Gate != null && Gate.Split(actor.position, target, out var wait, out exit))
            {
                if (!nav.CanReach(target, accuracy)) return false;
                Stage = Transit.Approach;
                target = wait;
                accuracy = .08f;
            }
            Goal = target;
            return NextSegment(accuracy, true);
        }

        internal bool Resume(float accuracy)
        {
            Goal = Destination;
            return NextSegment(accuracy, true);
        }

        internal RouteAction TryCross(float accuracy)
        {
            if (!Gate.Window(Distance(actor.position, exit), false) || !nav.ClearCorridor(actor.position, exit))
                return RouteAction.Wait;
            if (!nav.CanReach(Destination, accuracy) || !nav.Route(exit, .08f)) return RouteAction.NoPath;
            Stage = Transit.Exit;
            entered = false;
            crossingNoProgress = 0;
            lastRemaining = nav.Remaining;
            Goal = exit;
            return RouteAction.BeginCrossing;
        }

        internal RouteAction Advance(float dt, float accuracy, bool cancel, bool ending)
        {
            var here = actor.position;
            if (Gate.IsHazard(here)) entered = true;
            if (entered && Gate.Cleared(here, exit))
            {
                entered = false;
                Stage = Transit.None;
                return RouteAction.Cleared;
            }

            float distance = nav.Remaining;
            float clearanceDistance = Mathf.Max(distance, Distance(here, exit));
            bool viable = Gate.Window(clearanceDistance, entered) && nav.ClearCorridor(here, exit);
            if (!entered && (cancel || !viable))
            {
                nav.Stop();
                Stage = Transit.Approach;
                Goal = here;
                return RouteAction.StopBeforeEntry;
            }
            if (!viable) return RouteAction.Unsafe;
            bool lost = !ending && !nav.CanReach(Destination, accuracy);
            if (lost && !entered) return RouteAction.NoPath;
            if (lastRemaining - distance > .035f)
            {
                crossingNoProgress = 0;
                lastRemaining = distance;
            }
            else crossingNoProgress += dt;
            if (crossingNoProgress > 1) return RouteAction.Unsafe;
            return lost ? RouteAction.DeferNoPath : RouteAction.Walk;
        }

        // Recheck at the proposed endpoint during OnAnimatorMove. Update may
        // have observed a different Director tick.
        internal bool Permit(Vector3 point, bool ending)
        {
            // Include the last step out of the hazard. The body, not a path cursor,
            // decides which side of the line needs the stricter admission check.
            bool inside = Locked;
            if (!inside && !Hazard(point)) return true;
            if (Stage != Transit.Exit || Mathf.Abs(point.x - exit.x) >= 1.75f || (!inside && ending)) return false;
            var here = actor.position;
            return Gate.Window(Mathf.Max(nav.Remaining, Distance(here, exit)), inside) &&
                   nav.ClearCorridor(here, exit);
        }
    }
}
