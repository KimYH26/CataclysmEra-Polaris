using UnityEngine;
using UnityEngine.InputSystem;

namespace Polaris
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FieldExplorer : MonoBehaviour
    {
        [SerializeField] Camera view;
        [SerializeField, Min(1)] float walkSpeed = 4.4f;
        [SerializeField, Min(0.01f)] float lookSensitivity = 0.12f;
        [SerializeField, Min(0.1f)] float jumpHeight = 1.15f;
        const float Gravity = 20f;

        CharacterController body;
        float pitch;
        float verticalSpeed;
        public Camera View => view;
        internal FieldInventory Pack { private get; set; }

        public void PlaceAt(Transform marker)
        {
            if (!body) body = GetComponent<CharacterController>();
            body.enabled = false;
            transform.SetPositionAndRotation(marker.position, marker.rotation);
            view.transform.localRotation = Quaternion.identity;
            pitch = 0;
            verticalSpeed = 0;
            body.enabled = true;
        }

        public void Move(Vector2 direction, Vector2 look, bool sprint, float seconds, bool jumpPressed = false)
        {
            transform.Rotate(0, look.x * lookSensitivity, 0);
            pitch = Mathf.Clamp(pitch - look.y * lookSensitivity, -82, 82);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            var horizontal = transform.TransformDirection(new Vector3(direction.x, 0, direction.y));
            float load = Pack?.LoadFraction ?? 0f;
            float burden = Mathf.InverseLerp(FieldInventory.UnburdenedFraction, 1f, load);
            float speed = walkSpeed * Mathf.Lerp(1f, 0.7f, burden);
            if (sprint && load < FieldInventory.HeavyFraction) speed *= 1.5f;
            horizontal = Vector3.ClampMagnitude(horizontal, 1) * speed;
            if (body.isGrounded)
            {
                if (jumpPressed) verticalSpeed = Mathf.Sqrt(2f * Gravity * jumpHeight * Mathf.Lerp(1f, 0.75f, burden));
                else if (verticalSpeed < 0f) verticalSpeed = -2f;
            }
            verticalSpeed = Mathf.Max(-32f, verticalSpeed - Gravity * seconds);
            var hits = body.Move((horizontal + Vector3.up * verticalSpeed) * seconds);
            if ((hits & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;
        }

        public void ReadMovement(Keyboard keys, Mouse mouse)
        {
            var direction = new Vector2(
                (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
            Move(direction, mouse != null ? mouse.delta.ReadValue() : Vector2.zero,
                keys.leftShiftKey.isPressed, Time.deltaTime, keys.spaceKey.wasPressedThisFrame);
        }
    }
}
