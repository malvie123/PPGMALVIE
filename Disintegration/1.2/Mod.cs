namespace Disintegration
{
    public class Mod
    {
        public static void Main()
        {
            Dust.LoadSounds();
            ModAPI.Register<Bones>();
        }
    }
}
