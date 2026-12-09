// Fast access to other mods' members found by name (DETweaks 1.7.1).
//
// DETweaks finds Kerbalism's and RemoteTech's fields, properties and methods by name, so it needs neither mod to build.
// Reading them through reflection (FieldInfo.GetValue, MethodInfo.Invoke) is slow, boxes every number and needs an
// argument array per call: garbage on every read. Here each member found by name is compiled once, at the main menu,
// into a delegate that reads it as ordinary code would: no boxing, no arrays. The values are the same as reflection's.
//
// RemoteTech's dictionaries keyed by ship id (its network graph, its ground stations) are read through small generic
// helpers made for the dictionary's own value type, so their ids aren't boxed either.
//
// Anything that can't be compiled throws here, at the main menu; the caller then patches nothing, as when a member
// isn't found.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DETweaks
{
    internal static class Accessors
    {
        // An instance field or property, read as T (its own type, or a type it converts to without boxing).
        public static Func<object, T> Get<T>(MemberInfo m)
        {
            ParameterExpression o = Expression.Parameter(typeof(object), "o");
            return Expression.Lambda<Func<object, T>>(As(Member(Expression.Convert(o, m.DeclaringType), m), typeof(T)), o).Compile();
        }

        // A static field or property, read as T.
        public static Func<T> GetStatic<T>(MemberInfo m) => Expression.Lambda<Func<T>>(As(Member(null, m), typeof(T))).Compile();

        // An instance field or property, written from a T (an int for an enum).
        public static Action<object, T> Set<T>(MemberInfo m)
        {
            ParameterExpression o = Expression.Parameter(typeof(object), "o"), v = Expression.Parameter(typeof(T), "v");
            Expression target = Member(Expression.Convert(o, m.DeclaringType), m);
            return Expression.Lambda<Action<object, T>>(Expression.Assign(target, As(v, target.Type)), o, v).Compile();
        }

        // A static method, called with the delegate's arguments converted to the method's own types.
        public static D Call<D>(MethodInfo m) where D : Delegate
        {
            ParameterExpression[] ps = typeof(D).GetMethod("Invoke").GetParameters().Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
            ParameterInfo[] mp = m.GetParameters();
            if (!m.IsStatic || mp.Length != ps.Length) throw new ArgumentException("not a static method with " + ps.Length + " parameters: " + m);
            Expression call = Expression.Call(m, mp.Select((p, i) => As(ps[i], p.ParameterType)));
            Type ret = typeof(D).GetMethod("Invoke").ReturnType;
            return Expression.Lambda<D>(ret == typeof(void) ? call : As(call, ret), ps).Compile();
        }

        // ---- RemoteTech's dictionaries keyed by ship id (Dictionary<Guid, V>), read without boxing the ids ----

        // Every entry's id and value, in the dictionary's own order, into two lists (cleared first). V must be a list.
        public static Action<object, List<Guid>, List<IList>> Entries(Type dictionary) =>
            Helper<Action<object, List<Guid>, List<IList>>>(nameof(EntriesOf), ValueType(dictionary, true));

        // Every id, added to a set.
        public static Action<object, HashSet<Guid>> Keys(Type dictionary) =>
            Helper<Action<object, HashSet<Guid>>>(nameof(KeysOf), ValueType(dictionary, false));

        // One id's value, or null. V must be a list.
        public static Func<object, Guid, IList> Lookup(Type dictionary) =>
            Helper<Func<object, Guid, IList>>(nameof(LookupOf), ValueType(dictionary, true));

        static void EntriesOf<V>(object dictionary, List<Guid> ids, List<IList> values) where V : class, IList
        {
            ids.Clear();
            values.Clear();
            foreach (KeyValuePair<Guid, V> e in (Dictionary<Guid, V>)dictionary)
            {
                ids.Add(e.Key);
                values.Add(e.Value);
            }
        }

        static void KeysOf<V>(object dictionary, HashSet<Guid> into)
        {
            foreach (Guid g in ((Dictionary<Guid, V>)dictionary).Keys) into.Add(g);
        }

        static IList LookupOf<V>(object dictionary, Guid id) where V : class, IList =>
            ((Dictionary<Guid, V>)dictionary).TryGetValue(id, out V v) ? v : null;

        static Type ValueType(Type dictionary, bool list)
        {
            Type[] a = dictionary != null && dictionary.IsGenericType && dictionary.GetGenericTypeDefinition() == typeof(Dictionary<,>)
                ? dictionary.GetGenericArguments() : null;
            if (a == null || a[0] != typeof(Guid) || list && (!typeof(IList).IsAssignableFrom(a[1]) || a[1].IsValueType))
                throw new ArgumentException("not a dictionary of ship ids" + (list ? " to lists" : "") + ": " + dictionary);
            return a[1];
        }

        static D Helper<D>(string name, Type value) where D : Delegate =>
            (D)Delegate.CreateDelegate(typeof(D), typeof(Accessors).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).MakeGenericMethod(value));

        // ---- Expressions ----

        static Expression Member(Expression target, MemberInfo m)
        {
            if (m is FieldInfo f) return Expression.Field(target, f);
            if (m is PropertyInfo p) return Expression.Property(target, p);
            throw new ArgumentException("not a field or property: " + m);
        }

        // e as type t: the same expression if it already is one; else a conversion (a reference cast, a number to an enum
        // and back). Never a box: a value type is only ever read as its own type or converted to another value type.
        static Expression As(Expression e, Type t)
        {
            if (e.Type == t) return e;
            if (e.Type.IsValueType && !t.IsValueType) throw new ArgumentException("would box " + e.Type + " as " + t);
            return Expression.Convert(e, t);
        }
    }

    // Compares by object identity (RemoteTech's satellites, whatever their Equals does).
    internal sealed class SameObject : IEqualityComparer<object>
    {
        public static readonly SameObject Instance = new SameObject();
        public new bool Equals(object a, object b) => ReferenceEquals(a, b);
        public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
    }
}
