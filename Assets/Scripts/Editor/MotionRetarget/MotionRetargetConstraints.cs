using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal readonly struct Limb
    {
        private readonly Transform upper;
        private readonly Transform lower;
        internal readonly Transform End;

        internal Limb(RetargetRig rig, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
        {
            this.upper = rig.Bone(upper);
            this.lower = rig.Bone(lower);
            End = rig.Bone(end);
        }

        internal bool Valid => upper && lower && End && lower.IsChildOf(upper) && End.IsChildOf(lower);

        internal void Solve(Vector3 goal)
        {
            Vector3 origin = upper.position;
            Vector3 originalUpper = lower.position - origin;
            Vector3 originalLower = End.position - lower.position;
            float upperLength = originalUpper.magnitude;
            float lowerLength = originalLower.magnitude;
            if (Mathf.Min(upperLength, lowerLength) < .001f)
                return;

            Quaternion endRotation = End.rotation;
            Vector3 direction = goal - origin;
            Vector3 oldDirection = (End.position - origin).normalized;
            if (direction.sqrMagnitude < .00000001f)
                direction = oldDirection * .001f;
            float distance = Mathf.Clamp(direction.magnitude, Mathf.Abs(upperLength - lowerLength) + .0001f,
                upperLength + lowerLength - .0001f);
            direction.Normalize();

            Vector3 bend = Vector3.ProjectOnPlane(originalUpper, oldDirection);
            bend = Vector3.ProjectOnPlane(bend, direction);
            if (bend.sqrMagnitude < .00000001f)
                bend = Vector3.ProjectOnPlane(upper.up, direction);
            if (bend.sqrMagnitude < .00000001f)
                bend = Vector3.ProjectOnPlane(upper.right, direction);
            bend.Normalize();

            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
            Vector3 desiredUpper = direction * along + bend * height;
            Vector3 reach = origin + direction * distance;

            upper.rotation = Quaternion.FromToRotation(originalUpper, desiredUpper) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(End.position - lower.position, reach - lower.position) * lower.rotation;
            End.rotation = endRotation;
        }
    }

    internal sealed class FootContacts
    {
        internal readonly FootContactTrack Left;
        internal readonly FootContactTrack Right;
        internal int Count => Left.Count + Right.Count;

        internal FootContacts(Vector3[] left, Vector3[] right, float ankleY, float height, float speed, float rate)
        {
            Left = new FootContactTrack(left, ankleY, height, speed, rate);
            Right = new FootContactTrack(right, ankleY, height, speed, rate);
        }
    }

    internal sealed class FootContactTrack
    {
        private readonly List<Span> spans = new List<Span>();
        internal int Count => spans.Count;

        internal FootContactTrack(Vector3[] positions, float ankleY, float height, float speed, float rate)
        {
            int start = -1;
            for (int i = 0; i <= positions.Length; i++)
            {
                bool stable = i < positions.Length && IsStable(positions, i, ankleY, height, speed, rate);
                if (stable && start < 0)
                    start = i;
                if (stable || start < 0)
                    continue;

                if (i - start >= 3)
                {
                    Vector3 sum = Vector3.zero;
                    for (int j = start; j < i; j++)
                        sum += positions[j];
                    spans.Add(new Span(start, i - 1, sum / (i - start)));
                }
                start = -1;
            }
        }

        private static bool IsStable(Vector3[] positions, int frame, float ankleY, float height, float speed, float rate)
        {
            int before = Mathf.Max(0, frame - 1);
            int after = Mathf.Min(positions.Length - 1, frame + 1);
            float velocity = Vector3.Distance(positions[before], positions[after]) * rate / Mathf.Max(1, after - before);
            return Mathf.Abs(positions[frame].y - ankleY) <= height && velocity <= speed;
        }

        internal bool TryGet(int frame, float rate, out Vector3 anchor, out float weight)
        {
            int low = 0;
            int high = spans.Count - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                Span span = spans[middle];
                if (frame < span.First)
                    high = middle - 1;
                else if (frame > span.Last)
                    low = middle + 1;
                else
                {
                    anchor = span.Anchor;
                    int edge = Mathf.Min(frame - span.First, span.Last - frame);
                    float blend = Mathf.Min(Mathf.Max(1, rate * .08f), (span.Last - span.First) * .5f);
                    weight = Mathf.SmoothStep(0, 1, edge / blend);
                    return true;
                }
            }

            anchor = Vector3.zero;
            weight = 0;
            return false;
        }

        private readonly struct Span
        {
            internal readonly int First;
            internal readonly int Last;
            internal readonly Vector3 Anchor;

            internal Span(int first, int last, Vector3 anchor)
            {
                First = first;
                Last = last;
                Anchor = anchor;
            }
        }
    }
}
