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
            if (fields.Length != 4 || fields[0] != "v1" ||
                !Count(fields[1], out int health) || !Count(fields[2], out int mana) ||
                !Count(fields[3], out int reserve) || (role != ExplorerRole.Mage && mana != 0))
                throw new InvalidDataException("Invalid camp loadout.");
            return new CampLoadout(health, mana, reserve);
        }

        static bool Count(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count >= 0;

        protected override string Format(CampLoadout plan) => FormattableString.Invariant(
            $"v1|{plan.HealthTonics}|{plan.ManaTonics}|{plan.Reserve}");
    }
}
