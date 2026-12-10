using UnityEngine;

namespace Polaris
{
    // A separate consumable stack shares the carry limit but does not occupy specimen slots.
    public sealed class TonicStack
    {
        const float RepeatFactor = 0.9f;
        float fullRecovery, feedbackSeconds;
        double remaining;

        public int Count { get; private set; }
        public float UnitMassKg { get; private set; }
        public float MassKg => Count * UnitMassKg;
        public float NextRecovery { get; private set; }
        public float ResetSeconds { get; private set; }
        public float ResetIn => (float)remaining;
        public float LastGain { get; private set; }

        internal void Clear()
        {
            Count = 0;
            remaining = 0;
            NextRecovery = LastGain = feedbackSeconds = 0f;
        }

        internal void Issue(int count, float massKg, float recovery, float resetSeconds)
        {
            Clear();
            Count = Mathf.Max(0, count);
            UnitMassKg = Mathf.Max(0, massKg);
            NextRecovery = fullRecovery = Mathf.Max(1, recovery);
            ResetSeconds = Mathf.Max(0.1f, resetSeconds);
        }

        internal void Advance(float seconds)
        {
            if (feedbackSeconds > 0 && (feedbackSeconds -= seconds) <= 0) LastGain = 0;
            if (remaining <= 0) return;
            remaining -= seconds;
            if (remaining <= 0.000001)
            {
                remaining = 0;
                NextRecovery = fullRecovery;
            }
        }

        // Moving bottles changes only the carried count. Potency belongs to the explorer.
        internal void MoveToGround(int count) => Count -= count;
        internal void MoveToPack(int count) => Count += count;

        internal void Mirror(int count, float recovery, float reset, float gain)
        {
            Count = count;
            NextRecovery = recovery;
            remaining = reset;
            LastGain = gain;
            feedbackSeconds = gain > 0 ? 1f : 0f;
        }

        internal void Consume(float gain)
        {
            LastGain = gain;
            feedbackSeconds = 2f;
            Count--;
            // Base the next dose on potency, even when the player only needed part of this dose.
            NextRecovery *= RepeatFactor;
            remaining = ResetSeconds;
        }
    }
}
