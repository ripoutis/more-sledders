using System.IO;
using System.Reflection;
using MelonLoader;

[assembly: MelonInfo(typeof(MoreSledders.Melon.Starter), "More Sledders", "2.3.0", "Xyxes")]
[assembly: MelonGame("Hanki Games", "Sledders")]

namespace MoreSledders.Melon
{
    public sealed class Starter : MelonMod
    {
        public override void OnLateInitializeMelon()
        {
            var game = Path.GetDirectoryName(Path.GetDirectoryName(MelonAssembly.Location));
            var path = Path.Combine(Path.Combine(game, "MoreSledders"), "MoreSledders.dll");
            if (!File.Exists(path))
            {
                LoggerInstance.Error("MoreSledders.dll is not in " + Path.GetDirectoryName(path) + ". Installing More Sledders again puts it back.");
                return;
            }
            var boot = Assembly.LoadFrom(path).GetType("MoreSledders.Boot", true);
            boot.GetMethod("StartFrom").Invoke(null, new object[] { "MelonLoader" });
        }
    }
}
