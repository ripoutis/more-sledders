using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            MoreSledders.Boot.Start();
        }
    }
}

namespace MoreSledders
{
    public static class Boot
    {
        public const string Version = "2.0.0";

        public static string Root { get; private set; }
        public static string GameRoot { get; private set; }
        public static string ManagedDir { get; private set; }
        public static string CoreDir { get; private set; }
        public static string ModsDir { get; private set; }
        public static string ConfigDir { get; private set; }
        public static string LogsDir { get; private set; }

        private static bool started;
        private static bool unityReady;

        public static void Start()
        {
            if (started) return;
            started = true;
            try
            {
                Root = Path.GetDirectoryName(Path.GetFullPath(typeof(Boot).Assembly.Location));
                var process = Environment.GetEnvironmentVariable("DOORSTOP_PROCESS_PATH");
                GameRoot = !string.IsNullOrEmpty(process) ? Path.GetDirectoryName(process) : Path.GetDirectoryName(Root);
                var managed = Environment.GetEnvironmentVariable("DOORSTOP_MANAGED_FOLDER_DIR");
                if (string.IsNullOrEmpty(managed) || !Directory.Exists(managed))
                {
                    var exe = string.IsNullOrEmpty(process) ? "Sledders" : Path.GetFileNameWithoutExtension(process);
                    managed = Path.Combine(GameRoot, exe + "_Data", "Managed");
                }
                ManagedDir = managed;
                CoreDir = Path.Combine(Root, "core");
                ModsDir = Path.Combine(Root, "Mods");
                ConfigDir = Path.Combine(Root, "Config");
                LogsDir = Path.Combine(Root, "Logs");
                var old = Migrate(Path.Combine(GameRoot, "Sleep")) ? "Sleep" : Migrate(Path.Combine(GameRoot, "MegaCheats")) ? "MegaCheats" : null;
                Directory.CreateDirectory(ModsDir);
                Directory.CreateDirectory(ConfigDir);
                Directory.CreateDirectory(LogsDir);

                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                Log.Open(Path.Combine(LogsDir, "latest.log"));
                Log.Info("Loader", "More Sledders " + Version + " starting");
                Log.Info("Loader", "Game: " + GameRoot);
                if (old != null) Log.Info("Loader", "Brought settings, spots and mods over from " + old);
                PatchUnity();
            }
            catch (Exception e)
            {
                Crash(e);
            }
        }

        private static bool Migrate(string old)
        {
            try
            {
                if (Directory.Exists(ConfigDir) || !Directory.Exists(Path.Combine(old, "Config"))) return false;
                Copy(Path.Combine(old, "Config"), ConfigDir);
                if (Directory.Exists(Path.Combine(old, "Mods"))) Copy(Path.Combine(old, "Mods"), ModsDir);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                var dest = Path.Combine(to, Path.GetFileName(file));
                if (!File.Exists(dest)) File.Copy(file, dest);
            }
            foreach (var dir in Directory.GetDirectories(from)) Copy(dir, Path.Combine(to, Path.GetFileName(dir)));
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == name) return loaded;
            foreach (var dir in new[] { CoreDir, Root, ModsDir, ManagedDir })
            {
                if (dir == null) continue;
                var path = Path.Combine(dir, name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PatchUnity()
        {
            var path = Path.Combine(ManagedDir, "UnityEngine.CoreModule.dll");
            var resolver = new Mono.Cecil.DefaultAssemblyResolver();
            resolver.AddSearchDirectory(ManagedDir);
            resolver.AddSearchDirectory(Root);
            resolver.AddSearchDirectory(CoreDir);
            var parameters = new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver };
            using (var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(path, parameters))
            {
                var module = assembly.MainModule;
                var type = module.GetType("UnityEngine.Application");
                var cctor = type.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
                if (cctor == null)
                {
                    cctor = new Mono.Cecil.MethodDefinition(".cctor",
                        Mono.Cecil.MethodAttributes.Static | Mono.Cecil.MethodAttributes.Private
                        | Mono.Cecil.MethodAttributes.HideBySig | Mono.Cecil.MethodAttributes.SpecialName
                        | Mono.Cecil.MethodAttributes.RTSpecialName, module.TypeSystem.Void);
                    type.Methods.Add(cctor);
                    cctor.Body.GetILProcessor().Append(Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ret));
                }
                var hook = module.ImportReference(typeof(Boot).GetMethod("UnityReady", BindingFlags.Public | BindingFlags.Static));
                var il = cctor.Body.GetILProcessor();
                il.InsertBefore(cctor.Body.Instructions[0], il.Create(Mono.Cecil.Cil.OpCodes.Call, hook));
                using (var stream = new MemoryStream())
                {
                    assembly.Write(stream);
                    Assembly.Load(stream.ToArray());
                }
            }
            Log.Info("Loader", "Hooked UnityEngine.Application");
        }

        public static void UnityReady()
        {
            if (unityReady) return;
            unityReady = true;
            try
            {
                CreateHost();
            }
            catch (Exception e)
            {
                Crash(e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CreateHost()
        {
            Host.Create();
        }

        private static void Crash(Exception e)
        {
            try
            {
                Log.Error("Loader", e.ToString());
                var dir = LogsDir ?? Path.GetTempPath();
                File.WriteAllText(Path.Combine(dir, "boot-error.txt"), DateTime.Now + "\n" + e);
            }
            catch
            {
            }
        }
    }
}
