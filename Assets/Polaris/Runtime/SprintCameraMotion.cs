using UnityEngine;

namespace Polaris
{
    // One vertical cycle per footfall, one lateral cycle per pair of steps.
    // Always use the resting eye position so offsets never accumulate or change look angles.
    internal struct SprintCameraMotion
    {
        internal const float StepMetres = 1.65f;
        Transform eye;
        Vector3 rest;
        float phase, blend;

        internal void Advance(Transform view, float metres, bool groundedSprint, float seconds, float strength)
        {
            bool moving = groundedSprint && metres > .0001f && strength > 0f;
            if (!moving && !eye) return;
            if (!eye)
            {
                eye = view;
                rest = eye.localPosition;
            }
            if (moving) phase = Mathf.Repeat(phase + Mathf.PI * metres / StepMetres, 2f * Mathf.PI);
            blend = Mathf.MoveTowards(blend, moving ? 1f : 0f, seconds * (moving ? 5f : 7f));
            if (blend <= 0f) { Reset(); return; }
            float weight = Mathf.SmoothStep(0f, 1f, blend) * strength;
            eye.localPosition = rest + weight * new Vector3(.016f * Mathf.Sin(phase), -.028f * Mathf.Cos(2f * phase), 0f);
        }

        internal void Reset()
        {
            if (eye) eye.localPosition = rest;
            this = default;
        }
    }
}
