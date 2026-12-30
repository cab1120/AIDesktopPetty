#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.AI;

namespace Sakuramachi.Town
{
    // Only present in the standalone review scene. Input is converted to ordinary
    // movement intentions. The character and its animation still belong to D14.
    [DefaultExecutionOrder(20), DisallowMultipleComponent]
    public sealed class D14MotionReview : MonoBehaviour
    {
        public NpcLocomotion actor;
        public Camera view;
        public NavMeshData ground;

        NavMeshDataInstance surface;
        NavMeshAgent agent;
        MoveHandle ticket;
        Vector3 heading;
        bool running, steering;
        float nextPlan;
        int inputFrame = -1;
        float yaw, pitch = 11, distance = 3.35f;

        void OnEnable()
        {
            if (!actor || !view || !ground || !(agent = actor.GetComponent<NavMeshAgent>()))
            {
                Debug.LogError("Review scene bindings are incomplete.", this);
                enabled = false;
                return;
            }
            surface = NavMesh.AddNavMeshData(ground);
            if (!surface.valid)
            {
                Debug.LogError("Could not load the review court.", this);
                enabled = false;
                return;
            }
            agent.updatePosition = agent.updateRotation = agent.updateUpAxis = false;
            agent.enabled = actor.enabled = true;
            yaw = actor.transform.eulerAngles.y;
        }

        void OnDisable()
        {
            if (agent)
            {
                if (actor) actor.enabled = false;
                agent.enabled = false;
            }
            if (surface.valid) surface.Remove();
            ticket = null;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && ticket != null && actor) actor.Cancel(ticket);
        }

        void Update()
        {
            if (inputFrame == Time.frameCount) return;
            var keys = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            var orbit = Input.GetMouseButton(1)
                ? new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 3f : Vector2.zero;
            Drive(keys, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift),
                orbit, Input.mouseScrollDelta.y * .35f);

            // A fixed goal lets the observer orbit the moving character independently.
            if (ticket == null && keys.sqrMagnitude < .01f && Input.GetMouseButtonDown(0) &&
                Physics.Raycast(view.ScreenPointToRay(Input.mousePosition), out var hit, view.farClipPlane))
                WalkTo(hit.point);
        }

        public bool WalkTo(Vector3 point)
        {
            if (!isActiveAndEnabled || ticket != null) return false;
            var reply = actor.TryStart(MoveRequest.To(point), Ended);
            ticket = reply.Handle;
            steering = false;
            return reply.Status == StartStatus.Accepted;
        }

        void Ended(MoveResult result)
        {
            if (ticket == result.Handle) ticket = null;
            if (result.Outcome == MoveOutcome.Failed)
                Debug.LogWarning($"D14 review request {result.RequestId} failed: {result.Reason}", this);
        }

        // Automated checks can supply the same inputs before this component's Update.
        public void Drive(Vector2 axes, bool run, Vector2 orbitDegrees, float zoomMetres)
        {
            if (!isActiveAndEnabled || inputFrame == Time.frameCount) return;
            inputFrame = Time.frameCount;
            yaw = Mathf.Repeat(yaw + orbitDegrees.x, 360);
            pitch = Mathf.Clamp(pitch - orbitDegrees.y, -6, 72);
            distance = Mathf.Clamp(distance - zoomMetres, .85f, 7f);

            if (!actor.Navigation.Ready || actor.Current.CancelPending) return;
            if (axes.sqrMagnitude < .01f)
            {
                if (ticket != null && steering) actor.Cancel(ticket);
                return;
            }

            var direction = Quaternion.Euler(0, yaw, 0) * new Vector3(axes.x, 0, axes.y).normalized;
            float cosine = Vector3.Dot(direction, heading);
            if (ticket != null)
            {
                // A reversal needs a new start after the normal cancellation has landed.
                if (!steering || cosine < -.5f || actor.Turning && cosine < .7f)
                {
                    actor.Cancel(ticket);
                    return;
                }
                if (actor.Current.Phase == MovePhase.Braking ||
                    (run == running && cosine > .995f && Time.time < nextPlan)) return;
            }

            var start = actor.transform.position;
            // The existing planner uses route length to choose its gait. Keep the
            // walking horizon below the run-to-walk threshold after releasing Shift.
            float reach = run ? 14 : ticket == null ? 5 : 3.2f;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (NavMesh.Raycast(start, start + reach * direction, out var edge, filter))
                reach = Vector3.Dot(edge.position - start, direction) - .10f;
            var goal = start + direction * reach;
            if (reach < .65f || !actor.Navigation.ClearCorridor(start, goal))
            {
                if (ticket != null && cosine < .995f) actor.Cancel(ticket);
                return;
            }

            if (ticket == null)
            {
                ticket = actor.StartReview(goal, Ended).Handle;
                steering = true;
            }
            else if (!actor.SteerReview(ticket, goal))
            {
                actor.Cancel(ticket);
                return;
            }
            heading = direction;
            running = run;
            nextPlan = Time.time + .1f;
        }

        void LateUpdate()
        {
            float framing = Mathf.InverseLerp(.85f, 3.35f, distance);
            var pivot = actor.transform.position + Vector3.up * Mathf.Lerp(.23f, .83f, framing);
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            var back = rotation * Vector3.back;
            float radius = distance;
            if (Physics.SphereCast(pivot, .12f, back, out var hit, radius, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                radius = Mathf.Max(.15f, hit.distance - .03f);
            view.transform.SetPositionAndRotation(pivot + back * radius, rotation);
        }
    }
}
#endif
