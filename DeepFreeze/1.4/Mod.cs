namespace DeepFreeze
{
    public class Mod
    {
        public static void Main()
        {
            Effects.LoadSounds();
            ModAPI.Register<Ice>();
        }
    }
}
