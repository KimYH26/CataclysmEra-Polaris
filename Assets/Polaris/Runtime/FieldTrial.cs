using UnityEngine;
using UnityEngine.InputSystem;

namespace Polaris
{
    public sealed class FieldTrial : MonoBehaviour
    {
        public FieldRules rules;
        public FieldExplorer explorer;
        public Transform insertion;
        public Transform sampleStation;
        public GameObject sampleCanister;
        public Transform returnBeacon;
        public BoxCollider hazard;
        public FieldDisplay display;

        public Expedition Run { get; private set; }
        public bool Paused { get; private set; }
        float nextDamage;
        float warningUntil;

        void Awake()
        {
            Run = new Expedition(rules.startingHealth, rules.sampleBaseValue, rules.integrityLossPerDamage);
            SetCursor(false);
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (Run.Phase != ExpeditionPhase.InField)
            {
                if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) Deploy();
                return;
            }
            if (keys.escapeKey.wasPressedThisFrame) SetPaused(!Paused);
            if (Paused) return;
            explorer.ReadMovement(keys, Mouse.current);
            ResolveHazard(Time.time);
            if (keys.eKey.wasPressedThisFrame) Interact();
        }

        void LateUpdate() => display.Render(this);
        void OnApplicationFocus(bool focus)
        {
            if (!focus && Run != null && Run.Phase == ExpeditionPhase.InField) SetPaused(true);
        }

        public void Deploy()
        {
            if (!Run.Deploy()) return;
            explorer.PlaceAt(insertion);
            sampleCanister.SetActive(true);
            nextDamage = warningUntil = 0;
            SetPaused(false);
        }

        public bool Near(Transform site)
        {
            Vector3 offset = explorer.transform.position - site.position;
            return offset.sqrMagnitude <= rules.interactionRange * rules.interactionRange;
        }

        public void Interact()
        {
            if (Paused || Run.Phase != ExpeditionPhase.InField) return;
            if (Near(sampleStation) && Run.Collect()) sampleCanister.SetActive(false);
            else if (Near(returnBeacon) && Run.Extract()) SetCursor(false);
        }

        public void ResolveHazard(float now)
        {
            if (Paused || Run.Phase != ExpeditionPhase.InField || now < nextDamage) return;
            if (!hazard.bounds.Contains(explorer.transform.position + Vector3.up * 0.5f)) return;
            if (!Run.ApplyDamage(rules.hazardDamage)) return;
            nextDamage = now + rules.hazardInterval;
            warningUntil = now + 0.65f;
            if (Run.Phase == ExpeditionPhase.Lost) SetCursor(false);
        }

        public bool ShowingDamage => Time.time < warningUntil;

        public void SetPaused(bool value)
        {
            if (Run.Phase != ExpeditionPhase.InField) return;
            Paused = value;
            SetCursor(!value);
        }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void OnDisable() => SetCursor(false);
    }
}
