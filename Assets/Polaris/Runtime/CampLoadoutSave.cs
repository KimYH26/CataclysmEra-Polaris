using System;
using System.Globalization;
using System.IO;

namespace Polaris
{
    internal sealed class CampLoadoutSave : CampSetting<CampLoadout>
    {
        readonly ExplorerRole role;

        public CampLoadoutSave(string directory, ExplorerRole role)
            : base(directory, role == ExplorerRole.Mage ? "loadout-mage.txt" : "loadout-fighter.txt")
        {
            this.role = role;
            Load();
        }

        protected override CampLoadout Parse(string value)
        {
            var fields = value.Split('|');
            var gear = FieldGear.Carbine;
            if (fields.Length == 5 && fields[0] == "v2")
                gear = fields[4] switch
                {
                    "wisp" => FieldGear.Wisp,
                    "nova" => FieldGear.Nova,
                    "carbine" => FieldGear.Carbine,
                    _ => throw new InvalidDataException("Unknown camp gear.")
                };
            else if (fields.Length != 4 || fields[0] != "v1")
                throw new InvalidDataException("Invalid camp loadout version.");
            if (!Count(fields[1], out int health) || !Count(fields[2], out int mana) ||
                !Count(fields[3], out int reserve) || (role != ExplorerRole.Mage && mana != 0))
                throw new InvalidDataException("Invalid camp loadout.");
            return new CampLoadout(health, mana, reserve, gear);
        }

        static bool Count(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count >= 0;

        protected override string Format(CampLoadout plan)
        {
            var counts = FormattableString.Invariant($"{plan.HealthTonics}|{plan.ManaTonics}|{plan.Reserve}");
            return plan.Gear == FieldGear.Carbine ? "v1|" + counts :
                $"v2|{counts}|{plan.Gear.ToString().ToLowerInvariant()}";
        }
    }
}
