using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ExecutionPlan.Viewer
{
    // Managed memory of an object graph for the status bar: each reachable object once, as the 64-bit CLR sizes it,
    // within a few percent. Only reads fields, so it runs on a worker
    internal static class ModelSize
    {
        private const int Header = 16, MinObject = 24, Reference = 8;

        private sealed class Layout
        {
            public long Size; // The object's own size (a value type: its inline size, unpadded)
            public FieldInfo[] References; // The fields that hold references
            public FieldInfo[] Structs; // The value-type fields with references inside, walked into
        }

        private static readonly Dictionary<Type, Layout> Layouts = new Dictionary<Type, Layout>();

        // Size of a graph; besideModel: built over the plan's model, whose document, statements and operators are not counted
        public static long Of(object root, bool besideModel = false)
        {
            if (root == null) return 0;
            var seen = new HashSet<object>(ByReference.Instance) { root };
            var pending = new Stack<object>();
            pending.Push(root);
            long size = 0;
            while (pending.Count > 0) size += SizeAndChildren(pending.Pop(), pending, seen, besideModel);
            return size;
        }

        private static long SizeAndChildren(object o, Stack<object> pending, HashSet<object> seen, bool besideModel)
        {
            switch (o)
            {
                case PlanDocument _: case PlanStatement _: case PlanOperator _: if (besideModel) return 0; break;
                case string s: return Pad(Header + 4 + 2L * (s.Length + 1));
                case Delegate _: return 64; // Not followed: it would lead into the windows
                case Type _: case MemberInfo _: return 0;
            }
            var type = o.GetType();
            if (type.IsArray)
            {
                var array = (Array)o;
                var element = type.GetElementType();
                if (!element.IsValueType)
                {
                    foreach (var item in array) Visit(item, pending, seen);
                    return Pad(Header + 8 + (long)Reference * array.Length);
                }
                var layout = LayoutOf(element);
                if (layout.References.Length > 0 || layout.Structs.Length > 0)
                    foreach (var item in array) VisitStruct(item, layout, pending, seen);
                return Pad(Header + 8 + layout.Size * array.Length);
            }
            var own = LayoutOf(type);
            foreach (var f in own.References) Visit(f.GetValue(o), pending, seen);
            foreach (var f in own.Structs) VisitStruct(f.GetValue(o), LayoutOf(f.FieldType), pending, seen);
            return Math.Max(MinObject, Pad(Header + own.Size));
        }

        private static void VisitStruct(object boxed, Layout layout, Stack<object> pending, HashSet<object> seen)
        {
            if (boxed == null) return;
            foreach (var f in layout.References) Visit(f.GetValue(boxed), pending, seen);
            foreach (var f in layout.Structs) VisitStruct(f.GetValue(boxed), LayoutOf(f.FieldType), pending, seen);
        }

        private static void Visit(object child, Stack<object> pending, HashSet<object> seen)
        {
            if (child != null && seen.Add(child)) pending.Push(child);
        }

        // The fields of a type and its bases, sized as laid out inline
        private static Layout LayoutOf(Type type)
        {
            lock (Layouts)
            {
                if (Layouts.TryGetValue(type, out var known)) return known;
                var fields = new List<FieldInfo>();
                for (var t = type; t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
                    fields.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                var layout = new Layout
                {
                    References = fields.Where(f => !f.FieldType.IsValueType && !f.FieldType.IsPointer).ToArray(),
                    Structs = fields.Where(f => f.FieldType.IsValueType && !f.FieldType.IsPrimitive && !f.FieldType.IsEnum && HasReferences(f.FieldType)).ToArray(),
                    Size = fields.Sum(f => FieldSize(f.FieldType))
                };
                return Layouts[type] = layout;
            }
        }

        private static bool HasReferences(Type valueType) =>
            valueType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Any(f => !f.FieldType.IsValueType || (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.FieldType != valueType && HasReferences(f.FieldType)));

        private static long FieldSize(Type t)
        {
            if (!t.IsValueType || t.IsPointer) return Reference;
            if (t.IsEnum) t = Enum.GetUnderlyingType(t);
            if (t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte)) return 1;
            if (t == typeof(char) || t == typeof(short) || t == typeof(ushort)) return 2;
            if (t == typeof(int) || t == typeof(uint) || t == typeof(float)) return 4;
            if (t.IsPrimitive) return 8; // long, ulong, double, IntPtr
            if (t == typeof(decimal)) return 16;
            return Pad(LayoutOf(t).Size); // A struct: its fields, padded
        }

        private static long Pad(long size) => (size + 7) & ~7L;

        public sealed class ByReference : IEqualityComparer<object>
        {
            public static readonly ByReference Instance = new ByReference();
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }
    }
}
