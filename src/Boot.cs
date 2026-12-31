using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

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
        public const string Version = "2.3.0";

        public static string Root { get; private set; }
        public static string GameRoot { get; private set; }
        public static string ManagedDir { get; private set; }
        public static string CoreDir { get; private set; }
        public static string ModsDir { get; private set; }
        public static string ConfigDir { get; private set; }
        public static string LogsDir { get; private set; }

        internal static string Loader { get; private set; }
        internal static string Notice { get; private set; }

        private static bool started;
        private static bool unityReady;
        private static string step = "looking for its own folder";

        public static void Start()
        {
            if (!Prepare("Doorstop")) return;
            try
            {
                step = "hooking into the game";
                PatchUnity();
            }
            catch (Exception e)
            {
                Crash(e);
            }
        }

        public static void StartFrom(string loader)
        {
            if (Prepare(loader)) UnityReady();
        }

        private static bool Prepare(string loader)
        {
            if (started) return false;
            started = true;
            Loader = loader;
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
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                Log.Info("Loader", "More Sledders " + Version + " starting through " + loader);
                Log.Info("Loader", "Game: " + GameRoot);

                step = "opening its log";
                Directory.CreateDirectory(LogsDir);
                Log.Open(LogsDir);
                if (Log.FilePath == null) Log.Warn("Loader", "No log file: " + Log.OpenError);

                step = "checking its own files";
                CheckFiles();
                step = "bringing over old settings";
                if (!Migrate("Sleep")) Migrate("MegaCheats");
                step = "making its folders";
                Directory.CreateDirectory(ModsDir);
                Directory.CreateDirectory(ConfigDir);
                return true;
            }
            catch (Exception e)
            {
                Crash(e);
                return false;
            }
        }

        private static readonly string[] needed = { "0Harmony", "Mono.Cecil", "MonoMod.Utils", "MonoMod.RuntimeDetour" };

        private static void CheckFiles()
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            foreach (var name in needed)
            {
                if (Array.Exists(loaded, a => a.GetName().Name == name)) continue;
                var path = Path.Combine(CoreDir, name + ".dll");
                if (!File.Exists(path)) throw new FileNotFoundException("missing", Path.Combine("MoreSledders", "core", name + ".dll"));
                AssemblyName.GetAssemblyName(path);
            }
        }

        private static bool Migrate(string name)
        {
            var old = Path.Combine(GameRoot, name);
            if (Directory.Exists(ConfigDir) || !Directory.Exists(Path.Combine(old, "Config"))) return false;
            var half = ConfigDir + ".new";
            try
            {
                if (Directory.Exists(half)) Directory.Delete(half, true);
                if (Directory.Exists(Path.Combine(old, "Mods"))) Copy(Path.Combine(old, "Mods"), ModsDir);
                Copy(Path.Combine(old, "Config"), half);
                Directory.Move(half, ConfigDir);
                Log.Info("Loader", "Brought settings, spots and mods over from " + name);
                return true;
            }
            catch (IOException e)
            {
                NotMigrated(name, e);
            }
            catch (UnauthorizedAccessException e)
            {
                NotMigrated(name, e);
            }
            return false;
        }

        private static void NotMigrated(string name, Exception e)
        {
            Notice = "Your " + name + " settings could not be copied: " + e.Message;
            Log.Error("Loader", Notice + "\n" + e);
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
                step = "starting inside the game";
                CreateHost();
                File.Delete(Path.Combine(LogsDir, Report));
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

        private const string Report = "startup-error.txt";

        internal static void Stop(string during, Exception e)
        {
            step = during;
            Crash(e);
        }

        private static void Crash(Exception e)
        {
            var reason = Explain(e);
            Log.Error("Loader", "Stopped while " + step + ". " + reason + "\n" + e);
            var text = "More Sledders " + Version + " could not start.\r\n\r\nIt stopped while " + step + ".\r\n" + reason
                + "\r\n\r\nTime: " + DateTime.Now + "\r\nStarted by: " + Loader + "\r\nGame: " + GameRoot + "\r\nMod: " + Root + "\r\nSystem: " + Environment.OSVersion
                + "\r\n\r\n" + Log.Text() + "\r\n";
            Console.Error.WriteLine(text);
            string saved = null;
            foreach (var dir in new[] { LogsDir, Root, GameRoot, Path.GetTempPath() })
            {
                if (saved != null || string.IsNullOrEmpty(dir)) continue;
                try
                {
                    var path = Path.Combine(dir, Report);
                    File.WriteAllText(path, text);
                    saved = path;
                }
                catch (IOException problem)
                {
                    Console.Error.WriteLine("Could not write to " + dir + ": " + problem.Message);
                }
                catch (UnauthorizedAccessException problem)
                {
                    Console.Error.WriteLine("Could not write to " + dir + ": " + problem.Message);
                }
            }
            Message.Show("More Sledders could not start, so Sledders runs without it.\n\n" + reason + (saved == null ? "" : "\n\nDetails are in " + saved));
        }

        private static string Explain(Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            var missing = e as FileNotFoundException;
            if (missing != null) return "A file is missing: " + (string.IsNullOrEmpty(missing.FileName) ? missing.Message : missing.FileName) + ". Installing More Sledders again puts it back.";
            if (e is UnauthorizedAccessException) return "The system did not allow it to write to its folder. " + e.Message;
            var damaged = e as BadImageFormatException;
            if (damaged != null && !string.IsNullOrEmpty(damaged.FileName)) return "A file is damaged: " + Path.GetFileName(damaged.FileName) + ". Installing More Sledders again puts it right.";
            if (e is BadImageFormatException || e is TypeLoadException || e is MissingMemberException) return "A file does not fit this version of the game or is damaged. " + e.Message;
            return e.Message;
        }

        private static class Message
        {
            [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
            private static extern int Box(IntPtr owner, string text, string title, uint kind);

            internal static void Show(string text)
            {
                try
                {
                    Box(IntPtr.Zero, text, "More Sledders", 0x10030);
                }
                catch (DllNotFoundException e)
                {
                    Console.Error.WriteLine(e.Message);
                }
            }
        }
    }
}
