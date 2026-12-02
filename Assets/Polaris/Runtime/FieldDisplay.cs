using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class FieldDisplay : MonoBehaviour
    {
        public FieldTrial trial;
        VisualElement panel, hud;
        Label kicker, heading, description, report, objective, vitals, notice;
        Button action;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            panel = root.Q("panel");
            hud = root.Q("hud");
            kicker = root.Q<Label>("kicker");
            heading = root.Q<Label>("heading");
            description = root.Q<Label>("description");
            report = root.Q<Label>("report");
            objective = root.Q<Label>("objective");
            vitals = root.Q<Label>("vitals");
            notice = root.Q<Label>("notice");
            action = root.Q<Button>("action");
            action.clicked += Act;
        }

        void OnDisable()
        {
            if (action != null) action.clicked -= Act;
        }

        void Act()
        {
            if (trial.Paused) trial.SetPaused(false);
            else trial.Deploy();
        }

        public void Render(FieldTrial field)
        {
            var run = field.Run;
            bool active = run.Phase == ExpeditionPhase.InField;
            bool fieldView = active && !field.Paused;
            panel.style.display = fieldView ? DisplayStyle.None : DisplayStyle.Flex;
            hud.style.display = fieldView ? DisplayStyle.Flex : DisplayStyle.None;
            if (fieldView)
            {
                objective.text = run.CarriesSample ? "Return to the green beacon" : "Collect the sample at the blue station";
                vitals.text = run.CarriesSample ? $"HEALTH   {run.Health}     /     INTEGRITY   {run.Integrity:0}%"
                    : $"HEALTH   {run.Health}     /     CASE   EMPTY";
                string message = field.ShowingDamage ? "Exposure! Leave the amber ground." : "";
                if (field.Near(field.returnBeacon)) message = run.CarriesSample ? "[E]  Extract with sample" : "[E]  Extract empty-handed";
                else if (!run.CarriesSample && field.Near(field.sampleStation)) message = "[E]  Seal and collect sample";
                notice.text = message;
                notice.style.display = message.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                return;
            }

            if (active)
            {
                SetPanel("FIELD OPERATIONS", "Expedition paused", "Your expedition will resume in place.", "", "Resume   [Esc]");
            }
            else if (run.Phase == ExpeditionPhase.Briefing)
            {
                SetPanel("CAMP POLARIS    /    FIELD BRIEFING", "Recovery trial",
                    "Collect the blue sample case. Bring it through the green extraction gate. Amber ground damages the carrier and any sample in their care.",
                    "WASD  move     •     Mouse  look     •     Shift  run     •     E  interact", "Deploy   [Enter]");
            }
            else if (run.Phase == ExpeditionPhase.Lost)
            {
                SetPanel("CAMP POLARIS    /    FIELD REPORT", "Contact lost",
                    "The expedition ended before reaching the extraction gate.", "Samples recovered   0     /     Research value   0", "New trial   [Enter]");
            }
            else
            {
                SetPanel("CAMP POLARIS    /    FIELD REPORT", run.CarriesSample ? "Specimen recovered" : "Returned empty-handed",
                    run.CarriesSample ? $"Sample integrity   {run.Integrity:0}%     /     Research value   {run.ResearchValue} of {field.rules.sampleBaseValue}"
                        : "No sample was handed over. Research value   0",
                    $"Explorer returned     /     Health   {run.Health}", "New trial   [Enter]");
            }
        }

        void SetPanel(string category, string title, string body, string details, string button)
        {
            kicker.text = category;
            heading.text = title;
            description.text = body;
            report.text = details;
            action.text = button;
        }
    }
}
