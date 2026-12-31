using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace MoreSledders
{
    public static class R
    {
        public const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();
        private static readonly Dictionary<string, MemberInfo> members = new Dictionary<string, MemberInfo>();
        private static Assembly game;

        public static Assembly Game
        {
            get
            {
                if (game == null)
                    game = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
                return game;
            }
        }

        public static Type T(string name)
        {
            Type type;
            if (types.TryGetValue(name, out type) && type != null) return type;
            type = null;
            if (Game != null) type = Game.GetType(name, false);
            if (type == null)
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        type = assembly.GetType(name, false);
                    }
                    catch (Exception e)
                    {
                        Log.Once("Game version", "looking for " + name, e);
                    }
                    if (type != null) break;
                }
            }
            types[name] = type;
            return type;
        }

        public static MemberInfo Member(Type type, string name)
        {
            if (type == null) return null;
            var key = type.FullName + "::" + name;
            MemberInfo found;
            if (members.TryGetValue(key, out found)) return found;
            for (var t = type; t != null && found == null; t = t.BaseType)
            {
                var field = t.GetField(name, All | BindingFlags.DeclaredOnly);
                if (field != null) { found = field; break; }
                var property = t.GetProperty(name, All | BindingFlags.DeclaredOnly);
                if (property != null && property.GetIndexParameters().Length == 0) { found = property; break; }
                var getter = t.GetMethod("get_" + name, All | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (getter != null) { found = getter; break; }
            }
            members[key] = found;
            return found;
        }

        public static object Get(object owner, string name)
        {
            if (owner == null) return null;
            return Read(owner, Member(owner.GetType(), name));
        }

        public static object GetStatic(Type type, string name)
        {
            return Read(null, Member(type, name));
        }

        public static T Get<T>(object owner, string name, T fallback = default(T))
        {
            var value = Get(owner, name);
            return value is T ? (T)value : fallback;
        }

        public static object Read(object owner, MemberInfo member)
        {
            try
            {
                var field = member as FieldInfo;
                if (field != null) return field.GetValue(field.IsStatic ? null : owner);
                var property = member as PropertyInfo;
                if (property != null) return property.GetValue(owner, null);
                var method = member as MethodInfo;
                if (method != null) return method.Invoke(method.IsStatic ? null : owner, null);
            }
            catch (Exception e)
            {
                Log.Once("Game version", "reading " + member.Name, e);
            }
            return null;
        }

        public static bool Set(object owner, string name, object value)
        {
            if (owner == null) return false;
            return Write(owner, Member(owner.GetType(), name), value);
        }

        public static bool Write(object owner, MemberInfo member, object value)
        {
            try
            {
                var field = member as FieldInfo;
                if (field != null)
                {
                    field.SetValue(field.IsStatic ? null : owner, value);
                    return true;
                }
                var property = member as PropertyInfo;
                if (property != null && property.CanWrite)
                {
                    property.SetValue(owner, value, null);
                    return true;
                }
            }
            catch (Exception e)
            {
                Log.Once("Game version", "changing " + member.Name, e);
            }
            return false;
        }

        private struct MethodKey : IEquatable<MethodKey>
        {
            public Type Type;
            public string Name;
            public Type[] Args;

            public bool Equals(MethodKey o)
            {
                if (Type != o.Type || !string.Equals(Name, o.Name, StringComparison.Ordinal)) return false;
                if (Args == null || o.Args == null) return Args == null && o.Args == null;
                if (Args.Length != o.Args.Length) return false;
                for (int i = 0; i < Args.Length; i++)
                    if (Args[i] != o.Args[i]) return false;
                return true;
            }

            public override bool Equals(object o) { return o is MethodKey && Equals((MethodKey)o); }

            public override int GetHashCode()
            {
                var h = Type.GetHashCode() * 397 ^ (Name ?? "").GetHashCode();
                if (Args == null) return h;
                h = h * 31 + Args.Length;
                for (int i = 0; i < Args.Length; i++) h = h * 31 + (Args[i] == null ? 0 : Args[i].GetHashCode());
                return h;
            }
        }

        private static readonly Dictionary<MethodKey, MethodInfo> methods = new Dictionary<MethodKey, MethodInfo>();
        private static readonly Dictionary<Type, MemberInfo> instances = new Dictionary<Type, MemberInfo>();

        public static MethodInfo Method(Type type, string name, params Type[] args)
        {
            if (type == null || name == null) return null;
            var key = new MethodKey { Type = type, Name = name, Args = args };
            MethodInfo found;
            if (methods.TryGetValue(key, out found)) return found;
            found = Find(type, name, args);
            if (args != null) key.Args = (Type[])args.Clone();
            methods[key] = found;
            return found;
        }

        private static MethodInfo Find(Type type, string name, Type[] args)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                try
                {
                    var m = args == null ? t.GetMethod(name, All | BindingFlags.DeclaredOnly) : t.GetMethod(name, All | BindingFlags.DeclaredOnly, null, args, null);
                    if (m != null) return m;
                }
                catch (AmbiguousMatchException)
                {
                    return null;
                }
                catch (ArgumentNullException)
                {
                    return null;
                }
            }
            return null;
        }

        public static object Call(object owner, string name, Type[] signature, params object[] args)
        {
            if (owner == null) return null;
            var m = Method(owner.GetType(), name, signature);
            if (m == null) return null;
            return m.Invoke(owner, args);
        }

        public static object Instance(string typeName)
        {
            var type = T(typeName);
            if (type == null) return null;
            MemberInfo source;
            if (!instances.TryGetValue(type, out source))
            {
                var getter = type.GetMethod("get_Instance", All, null, Type.EmptyTypes, null);
                if (getter != null && getter.IsStatic) source = getter;
                else
                {
                    var field = type.GetField("Instance", All);
                    if (field != null && field.IsStatic) source = field;
                    else
                        foreach (var property in type.GetProperties(All | BindingFlags.DeclaredOnly))
                            if (property.PropertyType == type && property.GetGetMethod(true) != null && property.GetGetMethod(true).IsStatic) source = property.GetGetMethod(true);
                }
                instances[type] = source;
            }
            var method = source as MethodInfo;
            if (method != null)
            {
                try { return method.Invoke(null, null); }
                catch (TargetInvocationException e)
                {
                    Log.Once("Game", "getting " + typeName, e);
                    return null;
                }
            }
            var f = source as FieldInfo;
            return f != null ? f.GetValue(null) : null;
        }

        public static bool Alive(object o)
        {
            var u = o as UnityEngine.Object;
            if (!ReferenceEquals(u, null)) return u != null;
            return o != null;
        }

        private static readonly Dictionary<Type, FieldInfo> observableValue = new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<Type, MethodInfo> observableSetter = new Dictionary<Type, MethodInfo>();

        public static object ObservableGet(object observable)
        {
            if (observable == null) return null;
            var type = observable.GetType();
            FieldInfo field;
            if (!observableValue.TryGetValue(type, out field))
            {
                var arg = type.IsGenericType ? type.GetGenericArguments()[0] : null;
                field = arg == null ? null : type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(f => f.FieldType == arg);
                observableValue[type] = field;
            }
            return field == null ? null : field.GetValue(observable);
        }

        public static bool ObservableSet(object observable, object value)
        {
            if (observable == null) return false;
            var type = observable.GetType();
            MethodInfo setter;
            if (!observableSetter.TryGetValue(type, out setter))
            {
                var arg = type.IsGenericType ? type.GetGenericArguments()[0] : null;
                setter = arg == null ? null : type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .FirstOrDefault(m => m.ReturnType == typeof(void) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == arg);
                observableSetter[type] = setter;
            }
            if (setter == null) return false;
            try
            {
                setter.Invoke(observable, new[] { value });
                return true;
            }
            catch (Exception e)
            {
                Log.Once("Game version", "changing a game value", e);
                return false;
            }
        }
    }
}
