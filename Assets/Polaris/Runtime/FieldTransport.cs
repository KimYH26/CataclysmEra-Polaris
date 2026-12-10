using UnityEngine;

namespace Polaris
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FieldTransport : MonoBehaviour
    {
        public string direction;
        public Transform entry;
        public Transform[] seats;
        public Transform[] wheels;
        [Min(1f)] public float roadLength = 21f;
        [Min(1f)] public float travelSeconds = 4.2f;

        const float FadeSeconds = 0.85f;
        readonly FieldExplorer[] passengers = new FieldExplorer[4];
        Vector3 origin;
        BoxCollider hull;
        float elapsed;
        float distance;

        public int Occupancy { get; private set; }
        public int Capacity => Mathf.Min(passengers.Length, seats.Length);
        public bool Moving { get; private set; }
        internal float Elapsed => elapsed;
        internal int SeatOf(FieldExplorer passenger) => System.Array.IndexOf(passengers, passenger);

        internal void Release(FieldExplorer passenger)
        {
            int index = SeatOf(passenger);
            if (index < 0) return;
            passengers[index] = null;
            Occupancy--;
        }

        internal void Mirror(int count, bool moving, float seconds)
        {
            Occupancy = count;
            Moving = moving;
            if (moving && seconds > elapsed) Advance(seconds - elapsed);
        }
        public bool Arrived => Moving && elapsed >= travelSeconds + 0.15f;
        public float Fade => Moving ? Mathf.InverseLerp(travelSeconds - FadeSeconds, travelSeconds, elapsed) : 0f;

        void Awake()
        {
            origin = transform.position;
            hull = GetComponent<BoxCollider>();
        }

        public bool WithinReach(Vector3 position, float range) =>
            !Moving && (hull.ClosestPoint(position) - position).sqrMagnitude <= range * range;

        public bool Board(FieldExplorer passenger)
        {
            if (!passenger || Moving || passenger.Seated || Occupancy >= Capacity) return false;
            int index = System.Array.IndexOf(passengers, null);
            passengers[index] = passenger;
            passenger.Sit(seats[index]);
            Occupancy++;
            return true;
        }

        public bool Leave(FieldExplorer passenger)
        {
            if (Moving || !passenger) return false;
            int index = System.Array.IndexOf(passengers, passenger);
            if (index < 0) return false;
            passenger.PlaceAt(entry);
            passengers[index] = null;
            Occupancy--;
            return true;
        }

        public bool Depart()
        {
            if (Moving || Occupancy == 0) return false;
            Moving = true;
            return true;
        }

        internal void Advance(float seconds)
        {
            if (!Moving || Arrived) return;
            elapsed += seconds;
            float t = Mathf.Clamp01(elapsed / travelSeconds);
            float next = roadLength * t * t;
            foreach (var wheel in wheels)
                wheel.Rotate(Vector3.right, (next - distance) / 0.52f * Mathf.Rad2Deg, Space.Self);
            distance = next;
            transform.position = origin + transform.forward * distance;
        }

        internal void ResetForDeployment()
        {
            transform.position = origin;
            foreach (var wheel in wheels) wheel.localRotation = Quaternion.identity;
            Moving = false;
            elapsed = distance = 0f;
            foreach (var passenger in passengers)
                if (passenger) Leave(passenger);
            Occupancy = 0;
        }
    }
}
