using System;
using HarmonyLib;

namespace MoreSledders
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public sealed class ModInfoAttribute : Attribute
    {
        public string Name { get; private set; }
        public string Version { get; private set; }
        public string Author { get; private set; }
        public string Description { get; set; }

        public ModInfoAttribute(string name, string version, string author = "")
        {
            Name = name;
            Version = version;
            Author = author;
        }
    }

    public abstract class SleddersMod
    {
        public string Name { get; internal set; }
        public string Version { get; internal set; }
        public string Author { get; internal set; }
        public string Description { get; internal set; }
        public Logger Log { get; internal set; }
        public Prefs Prefs { get; internal set; }
        public Harmony Harmony { get; internal set; }
        public bool Enabled { get { return Entry != null && Entry.Enabled; } }

        internal ModEntry Entry;

        public virtual string MenuTitle { get { return null; } }
        public virtual int MenuOrder { get { return 100; } }

        public virtual void OnLoad() { }
        public virtual void OnEnable() { }
        public virtual void OnDisable() { }
        public virtual void OnUnload() { }
        public virtual void OnUpdate() { }
        public virtual void OnFixedUpdate() { }
        public virtual void OnLateUpdate() { }
        public virtual void OnGUI() { }
        public virtual void OnHud(Hud hud) { }
        public virtual void OnSceneLoaded(string scene, int index) { }
        public virtual void OnMenu(Page page) { }
    }
}
