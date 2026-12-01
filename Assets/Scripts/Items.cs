namespace ShortDrive
{
    public enum ItemKind { Food, Water }

    public static class Items
    {
        public static string Name(this ItemKind kind) => kind == ItemKind.Food ? "tin of food" : "bottle of water";
    }
}
