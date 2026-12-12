using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
#if BETTERKINGDOM_MACOS

namespace BepInEx.Unity.IL2CPP
{
    // Keeps the existing plugin lifecycle shared while mapping it to BepInEx 5's
    // BaseUnityPlugin on the Mono backend. Plugin.Awake/OnDestroy own callbacks.
    public abstract class BasePlugin : BepInEx.BaseUnityPlugin
    {
        protected BepInEx.Logging.ManualLogSource Log { get { return Logger; } }
        public abstract void Load();
        public virtual bool Unload() { return true; }
    }
}

namespace Il2CppInterop.Runtime.Attributes
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Field | AttributeTargets.Property)]
    internal sealed class HideFromIl2CppAttribute : Attribute { }
}

namespace Il2CppInterop.Runtime.Injection
{
    internal static class ClassInjector
    {
        internal static void RegisterTypeInIl2Cpp<T>() where T : class { }
    }
}

namespace Il2CppInterop.Runtime
{
    internal static class Il2CppType
    {
        internal static Type Of<T>() { return typeof(T); }
    }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    // Unity's Mono API uses CLR arrays; this adapter gives the shared source the
    // length/indexing surface used by its IL2CPP snapshots.
    internal sealed class Il2CppReferenceArray<T> : IEnumerable<T>
    {
        private readonly T[] _items;

        internal Il2CppReferenceArray(int length)
        {
            _items = new T[length];
        }

        private Il2CppReferenceArray(T[] items)
        {
            _items = items ?? Array.Empty<T>();
        }

        internal int Length { get { return _items.Length; } }
        internal int Count { get { return _items.Length; } }

        internal T this[int index]
        {
            get { return _items[index]; }
            set { _items[index] = value; }
        }

        public static implicit operator Il2CppReferenceArray<T>(T[] items)
        {
            return items == null ? null : new Il2CppReferenceArray<T>(items);
        }

        public static implicit operator T[](Il2CppReferenceArray<T> items)
        {
            return items == null ? null : items._items;
        }

        public IEnumerator<T> GetEnumerator() { return ((IEnumerable<T>)_items).GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return _items.GetEnumerator(); }
    }
}

#endif

namespace BetterKingdom.Collectors
{
    internal static class NativeObjectIdentity
    {
        internal static IntPtr Get(UnityEngine.Object instance)
        {
            if (instance == null) return IntPtr.Zero;
#if BETTERKINGDOM_MACOS
            return new IntPtr(instance.GetInstanceID());
#else
            return instance.Pointer;
#endif
        }
    }

    internal static class GameAccess
    {
        // Mono exposes the game's private fields directly; IL2CPP interop emits
        // properties for those same fields. Resolve both by exact member type.
        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();
        private static readonly Dictionary<string, PropertyInfo> Properties = new Dictionary<string, PropertyInfo>();
        private static readonly Dictionary<string, MethodInfo> Methods = new Dictionary<string, MethodInfo>();
        private static readonly Dictionary<string, Delegate> Getters = new Dictionary<string, Delegate>();
        private static readonly Dictionary<string, Delegate> Setters = new Dictionary<string, Delegate>();
        private static readonly Dictionary<Type, Dictionary<string, MethodInfo>> NoArgumentMethods =
            new Dictionary<Type, Dictionary<string, MethodInfo>>();
        private static readonly Dictionary<MethodInfo, Delegate> NoArgumentInvokers =
            new Dictionary<MethodInfo, Delegate>();
        private static readonly object CacheLock = new object();

        private delegate T ValueGetter<T>(object instance);
        private delegate void ValueSetter<T>(object instance, T value);

        internal static T Read<T>(object instance, string fieldName)
        {
            return instance == null ? default(T) : GetGetter<T>(instance.GetType(), fieldName)(instance);
        }

        internal static T Write<T>(object instance, string fieldName, T value)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            GetSetter<T>(instance.GetType(), fieldName)(instance, value);
            return value;
        }

        internal static T ReadStatic<T>(Type declaringType, string fieldName)
        {
            object value = FindField(declaringType, fieldName).GetValue(null);
            return value == null ? default(T) : (T)value;
        }

        internal static T ReadConstant<T>(Type declaringType, string fieldName)
        {
            object value = FindField(declaringType, fieldName).GetRawConstantValue();
            return (T)Convert.ChangeType(value, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static T ReadProperty<T>(object instance, string propertyName)
        {
            if (instance == null) return default(T);
            PropertyInfo property = FindProperty(instance.GetType(), propertyName);
            MethodInfo getter = property.GetGetMethod(true);
            object value = getter.Invoke(instance, null);
            return value == null ? default(T) : (T)value;
        }

        internal static T Invoke<T>(object instance, string methodName, params object[] arguments)
        {
            object value = InvokeMethod(instance, methodName, arguments);
            return value == null ? default(T) : (T)value;
        }

        internal static T Invoke<T>(object instance, string methodName)
        {
#if BETTERKINGDOM_MONO
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            MethodInfo method = FindNoArgumentMethod(instance.GetType(), methodName);
            if (method == null) throw new MissingMethodException(instance.GetType().FullName, methodName);
            if (method.ReturnType == typeof(void) ||
                (method.ReturnType != typeof(T) &&
                    (method.ReturnType.IsValueType || !typeof(T).IsAssignableFrom(method.ReturnType))))
            {
                object reflected = InvokeMethod(instance, methodName, Array.Empty<object>());
                return reflected == null ? default(T) : (T)reflected;
            }

            Func<object, T> invoker;
            lock (CacheLock)
            {
                if (!NoArgumentInvokers.TryGetValue(method, out Delegate cached))
                {
                    cached = BuildNoArgumentInvoker<T>(method);
                    NoArgumentInvokers[method] = cached;
                }
                invoker = (Func<object, T>)cached;
            }
            return invoker(instance);
#else
            object value = InvokeMethod(instance, methodName, Array.Empty<object>());
            return value == null ? default(T) : (T)value;
#endif
        }

        internal static void Invoke(object instance, string methodName)
        {
#if BETTERKINGDOM_MONO
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            MethodInfo method = FindNoArgumentMethod(instance.GetType(), methodName);
            if (method == null) throw new MissingMethodException(instance.GetType().FullName, methodName);
            Action<object> invoker;
            lock (CacheLock)
            {
                if (!NoArgumentInvokers.TryGetValue(method, out Delegate cached))
                {
                    cached = BuildNoArgumentInvoker(method);
                    NoArgumentInvokers[method] = cached;
                }
                invoker = (Action<object>)cached;
            }
            invoker(instance);
#else
            InvokeMethod(instance, methodName, Array.Empty<object>());
#endif
        }

#if BETTERKINGDOM_MONO
        private static MethodInfo FindNoArgumentMethod(Type type, string name)
        {
            lock (CacheLock)
            {
                if (NoArgumentMethods.TryGetValue(type, out Dictionary<string, MethodInfo> methods) &&
                    methods.TryGetValue(name, out MethodInfo cached)) return cached;

                MethodInfo found = null;
                for (Type current = type; current != null && found == null; current = current.BaseType)
                {
                    MethodInfo[] candidates = current.GetMethods(
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        MethodInfo candidate = candidates[i];
                        if (candidate.Name == name && !candidate.ContainsGenericParameters &&
                            candidate.GetParameters().Length == 0)
                        { found = candidate; break; }
                    }
                }

                if (!NoArgumentMethods.TryGetValue(type, out methods))
                    NoArgumentMethods[type] = methods = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
                methods[name] = found;
                return found;
            }
        }

        private static Delegate BuildNoArgumentInvoker<T>(MethodInfo method)
        {
            var dynamicMethod = new DynamicMethod("BetterKingdom_Invoke_" + method.Name,
                typeof(T), new[] { typeof(object) }, typeof(GameAccess), true);
            ILGenerator il = dynamicMethod.GetILGenerator();
            if (!method.IsStatic)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, method.DeclaringType);
            }
            il.Emit(method.IsStatic || !method.IsVirtual || method.IsFinal ? OpCodes.Call : OpCodes.Callvirt, method);
            if (method.ReturnType != typeof(T)) il.Emit(OpCodes.Castclass, typeof(T));
            il.Emit(OpCodes.Ret);
            return dynamicMethod.CreateDelegate(typeof(Func<object, T>));
        }

        private static Delegate BuildNoArgumentInvoker(MethodInfo method)
        {
            if (method.ReturnType != typeof(void))
                throw new InvalidOperationException("Method is not a no-argument void method: " + method.DeclaringType.FullName + "." + method.Name);
            var dynamicMethod = new DynamicMethod("BetterKingdom_Invoke_" + method.Name,
                typeof(void), new[] { typeof(object) }, typeof(GameAccess), true);
            ILGenerator il = dynamicMethod.GetILGenerator();
            if (!method.IsStatic)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, method.DeclaringType);
            }
            il.Emit(method.IsStatic || !method.IsVirtual || method.IsFinal ? OpCodes.Call : OpCodes.Callvirt, method);
            il.Emit(OpCodes.Ret);
            return dynamicMethod.CreateDelegate(typeof(Action<object>));
        }
#endif

        internal static void Invoke(object instance, string methodName, params object[] arguments)
        {
            InvokeMethod(instance, methodName, arguments);
        }

        private static object InvokeMethod(object instance, string methodName, object[] arguments)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            MethodInfo method = FindMethod(instance.GetType(), methodName, arguments ?? Array.Empty<object>());
            try { return method.Invoke(instance, arguments); }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            FieldInfo field = FindFieldOrNull(type, name);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            return field;
        }

        private static FieldInfo FindFieldOrNull(Type type, string name)
        {
            string key = type.AssemblyQualifiedName + "|F|" + name;
            lock (CacheLock)
            {
                if (Fields.TryGetValue(key, out FieldInfo cached)) return cached;
                for (Type current = type; current != null; current = current.BaseType)
                {
                    FieldInfo field = current.GetField(name,
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (field == null) continue;
                    Fields[key] = field;
                    return field;
                }
                Fields[key] = null;
            }
            return null;
        }

        private static ValueGetter<T> GetGetter<T>(Type type, string name)
        {
            string key = type.AssemblyQualifiedName + "|G|" + name + "|" + typeof(T).AssemblyQualifiedName;
            lock (CacheLock)
            {
                if (Getters.TryGetValue(key, out Delegate cached)) return (ValueGetter<T>)cached;
                FieldInfo field = FindFieldOrNull(type, name);
                PropertyInfo property = FindPropertyOrNull(type, name);
                Type memberType = field != null && field.FieldType == typeof(T) ? field.FieldType : property == null ? null : property.PropertyType;
                if (memberType != typeof(T))
                    throw new InvalidOperationException("Game member type mismatch for " + type.FullName + "." + name + ": expected " + typeof(T).FullName + ", found " + (memberType == null ? "<missing>" : memberType.FullName) + ".");

                MethodInfo getter = field == null || field.FieldType != typeof(T) ? property.GetGetMethod(true) : null;
                if (field != null && field.FieldType == typeof(T) && field.IsLiteral)
                    throw new InvalidOperationException("Game member is a literal constant and cannot be read as an instance value: " + type.FullName + "." + name + ".");
                if (getter == null && (field == null || field.FieldType != typeof(T)))
                    throw new MissingMethodException(type.FullName, "get_" + name);

                Type declaringType = field != null && field.FieldType == typeof(T) ? field.DeclaringType : getter.DeclaringType;
                bool isStatic = field != null && field.FieldType == typeof(T) ? field.IsStatic : getter.IsStatic;
                var method = new DynamicMethod("BetterKingdom_Get_" + name, typeof(T),
                    new[] { typeof(object) }, typeof(GameAccess), true);
                ILGenerator il = method.GetILGenerator();
                if (!isStatic)
                {
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(declaringType.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, declaringType);
                }
                if (field != null && field.FieldType == typeof(T))
                    il.Emit(isStatic ? OpCodes.Ldsfld : OpCodes.Ldfld, field);
                else
                    il.Emit(isStatic ? OpCodes.Call : OpCodes.Callvirt, getter);
                il.Emit(OpCodes.Ret);
                var accessor = (ValueGetter<T>)method.CreateDelegate(typeof(ValueGetter<T>));
                Getters[key] = accessor;
                return accessor;
            }
        }

        private static ValueSetter<T> GetSetter<T>(Type type, string name)
        {
            string key = type.AssemblyQualifiedName + "|S|" + name + "|" + typeof(T).AssemblyQualifiedName;
            lock (CacheLock)
            {
                if (Setters.TryGetValue(key, out Delegate cached)) return (ValueSetter<T>)cached;
                FieldInfo field = FindFieldOrNull(type, name);
                PropertyInfo property = FindPropertyOrNull(type, name);
                bool useField = field != null && field.FieldType == typeof(T);
                Type memberType = useField ? field.FieldType : property == null ? null : property.PropertyType;
                if (memberType != typeof(T))
                    throw new InvalidOperationException("Game member type mismatch for " + type.FullName + "." + name + ": expected " + typeof(T).FullName + ", found " + (memberType == null ? "<missing>" : memberType.FullName) + ".");
                if (useField && (field.IsLiteral || field.IsInitOnly))
                    throw new InvalidOperationException("Game member is read-only: " + type.FullName + "." + name + ".");

                MethodInfo setter = useField ? null : property.GetSetMethod(true);
                if (setter == null && !useField) throw new MissingMethodException(type.FullName, "set_" + name);
                Type declaringType = useField ? field.DeclaringType : setter.DeclaringType;
                bool isStatic = useField ? field.IsStatic : setter.IsStatic;
                var method = new DynamicMethod("BetterKingdom_Set_" + name, typeof(void),
                    new[] { typeof(object), typeof(T) }, typeof(GameAccess), true);
                ILGenerator il = method.GetILGenerator();
                if (!isStatic)
                {
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(declaringType.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, declaringType);
                }
                il.Emit(OpCodes.Ldarg_1);
                if (useField)
                    il.Emit(isStatic ? OpCodes.Stsfld : OpCodes.Stfld, field);
                else
                    il.Emit(isStatic ? OpCodes.Call : OpCodes.Callvirt, setter);
                il.Emit(OpCodes.Ret);
                var accessor = (ValueSetter<T>)method.CreateDelegate(typeof(ValueSetter<T>));
                Setters[key] = accessor;
                return accessor;
            }
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            PropertyInfo property = FindPropertyOrNull(type, name);
            if (property == null) throw new MissingMemberException(type.FullName, name);
            return property;
        }

        private static PropertyInfo FindPropertyOrNull(Type type, string name)
        {
            string key = type.AssemblyQualifiedName + "|P|" + name;
            lock (CacheLock)
            {
                if (Properties.TryGetValue(key, out PropertyInfo cached)) return cached;
                for (Type current = type; current != null; current = current.BaseType)
                {
                    PropertyInfo property = current.GetProperty(name,
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (property == null) continue;
                    Properties[key] = property;
                    return property;
                }
                Properties[key] = null;
            }
            return null;
        }

        private static MethodInfo FindMethod(Type type, string name, object[] arguments)
        {
            string key = type.AssemblyQualifiedName + "|M|" + name + "|" +
                string.Join(";", Array.ConvertAll(arguments, argument => argument == null ? "<null>" : argument.GetType().AssemblyQualifiedName));
            lock (CacheLock)
            {
                if (Methods.TryGetValue(key, out MethodInfo cached)) return cached;
                for (Type current = type; current != null; current = current.BaseType)
                {
                    MethodInfo best = null;
                    foreach (MethodInfo candidate in current.GetMethods(
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (candidate.Name != name) continue;
                        ParameterInfo[] parameters = candidate.GetParameters();
                        if (parameters.Length != arguments.Length) continue;
                        bool fits = true;
                        for (int i = 0; i < parameters.Length; i++)
                        {
                            object argument = arguments[i];
                            Type parameterType = parameters[i].ParameterType;
                            if (argument == null ? parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null
                                : !parameterType.IsInstanceOfType(argument))
                            { fits = false; break; }
                        }
                        if (!fits) continue;
                        if (best == null || IsMoreSpecific(candidate, best)) best = candidate;
                    }
                    if (best == null) continue;
                    Methods[key] = best;
                    return best;
                }
            }
            throw new MissingMethodException(type.FullName, name);
        }

        private static bool IsMoreSpecific(MethodInfo candidate, MethodInfo current)
        {
            ParameterInfo[] candidateParameters = candidate.GetParameters();
            ParameterInfo[] currentParameters = current.GetParameters();
            bool moreSpecific = false;
            for (int i = 0; i < candidateParameters.Length; i++)
            {
                Type candidateType = candidateParameters[i].ParameterType;
                Type currentType = currentParameters[i].ParameterType;
                if (candidateType == currentType) continue;
                if (!currentType.IsAssignableFrom(candidateType)) return false;
                moreSpecific = true;
            }
            return moreSpecific;
        }
    }

    internal static class MonoCastExtensions
    {
        internal static T TryCast<T>(this object instance) where T : class
        {
            return instance as T;
        }
    }
}
