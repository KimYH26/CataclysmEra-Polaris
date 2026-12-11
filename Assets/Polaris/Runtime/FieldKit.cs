namespace Polaris
{
    // Values are persisted in camp plans and sent to the host.
    public enum FieldGear : byte { Carbine = 0, Wisp = 1, Nova = 2 }

    internal static class FieldKit
    {
        internal static bool Valid(FieldGear gear) =>
            gear == FieldGear.Carbine || gear == FieldGear.Wisp || gear == FieldGear.Nova;

        internal static string Title(FieldGear gear) => gear switch
        {
            FieldGear.Wisp => "Wisp",
            FieldGear.Nova => "Nova",
            _ => "Field Carbine"
        };

        internal static string Caption(FieldGear gear) => gear switch
        {
            FieldGear.Wisp => "Compact pistol",
            FieldGear.Nova => "Heavy rifle",
            _ => "Field carbine"
        };
    }
}
