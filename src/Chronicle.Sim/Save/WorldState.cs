using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using Chronicle.Sim.Core;

namespace Chronicle.Sim.Save;

/// <summary>
/// Saves a world as it stands, every field of every object, and loads it back without replaying its history.
/// The object graph is written as it is in memory: shared references stay shared, cycles are fine, and collections
/// keep their exact internal order, so the loaded world goes on exactly as the saved one would have. The game rules
/// (<see cref="GameData"/>) are not written; references into them are stored as positions and reattached on load.
/// Event subscribers are dropped. A save only loads into the build that wrote it, and the state hash checks that.
/// </summary>
public static class WorldState
{
    const int Magic = 0x53574C43; // "CLWS"
    const int Version = 2;

    public static void Write(World w, Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        using var bw = new BinaryWriter(gz);
        bw.Write(Magic);
        bw.Write(Version);
        bw.Write(w.StateHash());
        new GraphWriter(bw, Externals(w.Data)).Value(w, typeof(World));
    }

    public static World Read(GameData data, Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
        using var br = new BinaryReader(gz);
        if (br.ReadInt32() != Magic) throw new InvalidDataException("Not a saved world.");
        if (br.ReadInt32() != Version) throw new InvalidDataException("This save was made by a different version.");
        ulong hash = br.ReadUInt64();
        var w = (World)new GraphReader(br, Externals(data).Keys.ToList()).Value(typeof(World))!;
        if (w.StateHash() != hash) throw new InvalidDataException("This save was made with different rules or a different build.");
        return w;
    }

    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    static readonly Dictionary<Type, FieldInfo[]> fieldCache = [];

    /// <summary>Every instance field of a type, base class first, in declaration order.</summary>
    static FieldInfo[] FieldsOf(Type t)
    {
        lock (fieldCache)
        {
            if (fieldCache.TryGetValue(t, out var cached)) return cached;
            var chain = new List<Type>();
            for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) chain.Add(b);
            chain.Reverse();
            return fieldCache[t] = chain.SelectMany(b => b.GetFields(Fields).OrderBy(f => f.MetadataToken)).ToArray();
        }
    }

    static bool IsLeaf(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal);

    /// <summary>Hash collections keyed by strings are rebuilt on load: string hash codes change from run to run.</summary>
    static bool Rebuilt(Type t) => t.IsGenericType
        && (t.GetGenericTypeDefinition() == typeof(Dictionary<,>) || t.GetGenericTypeDefinition() == typeof(HashSet<>))
        && t.GetGenericArguments()[0] == typeof(string);

    /// <summary>The objects of the game rules, numbered in a fixed order, so the same rules loaded again number the same.</summary>
    static Dictionary<object, int> Externals(GameData data)
    {
        var found = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        Walk(data, typeof(GameData));
        return found;

        void Walk(object? o, Type declared)
        {
            if (o == null) return;
            var t = o.GetType();
            if (IsLeaf(t) || o is Delegate) return;
            if (!t.IsValueType)
            {
                if (found.ContainsKey(o)) return;
                found[o] = found.Count;
            }
            if (o is Array arr)
            {
                var et = t.GetElementType()!;
                if (IsLeaf(et)) return;
                foreach (var e in arr) Walk(e, et);
                return;
            }
            foreach (var f in FieldsOf(t)) Walk(f.GetValue(o), f.FieldType);
        }
    }

    // Value tags for references.
    const byte Null = 0, Seen = 1, External = 2, Fresh = 3;

    sealed class GraphWriter(BinaryWriter w, Dictionary<object, int> externals)
    {
        readonly Dictionary<object, int> ids = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<Type, int> types = [];

        public void Value(object? v, Type declared)
        {
            if (Nullable.GetUnderlyingType(declared) is { } inner)
            {
                w.Write(v != null);
                if (v != null) Inline(v, inner);
                return;
            }
            if (declared.IsValueType)
            {
                Inline(v!, declared);
                return;
            }
            if (v == null || v is Delegate) { w.Write(Null); return; }
            if (externals.TryGetValue(v, out int ext)) { w.Write(External); w.Write(ext); return; }
            if (!v.GetType().IsValueType && ids.TryGetValue(v, out int id)) { w.Write(Seen); w.Write(id); return; }
            w.Write(Fresh);
            var t = v.GetType();
            TypeRef(t);
            if (!t.IsValueType) ids[v] = ids.Count;
            Content(v, t);
        }

        /// <summary>A value of a value type, written in place: a number, an enum, or a struct field by field.</summary>
        void Inline(object v, Type t)
        {
            if (t.IsEnum) { Primitive(Convert.ChangeType(v, Enum.GetUnderlyingType(t)), Enum.GetUnderlyingType(t)); return; }
            if (t.IsPrimitive || t == typeof(decimal)) { Primitive(v, t); return; }
            foreach (var f in FieldsOf(t)) Value(f.GetValue(v), f.FieldType);
        }

        void Primitive(object v, Type t)
        {
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Boolean: w.Write((bool)v); break;
                case TypeCode.Byte: w.Write((byte)v); break;
                case TypeCode.SByte: w.Write((sbyte)v); break;
                case TypeCode.Int16: w.Write((short)v); break;
                case TypeCode.UInt16: w.Write((ushort)v); break;
                case TypeCode.Int32: w.Write((int)v); break;
                case TypeCode.UInt32: w.Write((uint)v); break;
                case TypeCode.Int64: w.Write((long)v); break;
                case TypeCode.UInt64: w.Write((ulong)v); break;
                case TypeCode.Single: w.Write((float)v); break;
                case TypeCode.Double: w.Write((double)v); break;
                case TypeCode.Char: w.Write((char)v); break;
                case TypeCode.Decimal: w.Write((decimal)v); break;
                default: throw new NotSupportedException($"Cannot save a {t}.");
            }
        }

        void TypeRef(Type t)
        {
            if (types.TryGetValue(t, out int id)) { w.Write(id); return; }
            types[t] = types.Count;
            w.Write(-1);
            w.Write(t.AssemblyQualifiedName!);
        }

        void Content(object v, Type t)
        {
            if (v is string s) { w.Write(s); return; }
            if (t.IsValueType) { Inline(v, t); return; }
            if (v is Array arr)
            {
                var et = t.GetElementType()!;
                w.Write(arr.Length);
                if (et.IsPrimitive)
                {
                    var bytes = new byte[Buffer.ByteLength(arr)];
                    Buffer.BlockCopy(arr, 0, bytes, 0, bytes.Length);
                    w.Write(bytes);
                }
                else foreach (var e in arr) Value(e, et);
                return;
            }
            if (Rebuilt(t))
            {
                var args = t.GetGenericArguments();
                if (v is IDictionary d)
                {
                    w.Write(d.Count);
                    foreach (DictionaryEntry e in d) { Value(e.Key, args[0]); Value(e.Value, args[1]); }
                }
                else
                {
                    var items = ((IEnumerable)v).Cast<object>().ToList();
                    w.Write(items.Count);
                    foreach (var e in items) Value(e, args[0]);
                }
                return;
            }
            foreach (var f in FieldsOf(t)) Value(f.GetValue(v), f.FieldType);
        }
    }

    sealed class GraphReader(BinaryReader r, List<object> externals)
    {
        readonly List<object> ids = [];
        readonly List<Type> types = [];

        public object? Value(Type declared)
        {
            if (Nullable.GetUnderlyingType(declared) is { } inner) return r.ReadBoolean() ? Inline(inner) : null;
            if (declared.IsValueType) return Inline(declared);
            switch (r.ReadByte())
            {
                case Null: return null;
                case Seen: return ids[r.ReadInt32()];
                case External: return externals[r.ReadInt32()];
            }
            var t = TypeRef();
            return Content(t);
        }

        object Inline(Type t)
        {
            if (t.IsEnum) return Enum.ToObject(t, Primitive(Enum.GetUnderlyingType(t)));
            if (t.IsPrimitive || t == typeof(decimal)) return Primitive(t);
            object box = RuntimeHelpers.GetUninitializedObject(t);
            foreach (var f in FieldsOf(t)) f.SetValue(box, Value(f.FieldType));
            return box;
        }

        object Primitive(Type t) => Type.GetTypeCode(t) switch
        {
            TypeCode.Boolean => r.ReadBoolean(),
            TypeCode.Byte => r.ReadByte(),
            TypeCode.SByte => r.ReadSByte(),
            TypeCode.Int16 => r.ReadInt16(),
            TypeCode.UInt16 => r.ReadUInt16(),
            TypeCode.Int32 => r.ReadInt32(),
            TypeCode.UInt32 => r.ReadUInt32(),
            TypeCode.Int64 => r.ReadInt64(),
            TypeCode.UInt64 => r.ReadUInt64(),
            TypeCode.Single => r.ReadSingle(),
            TypeCode.Double => r.ReadDouble(),
            TypeCode.Char => r.ReadChar(),
            TypeCode.Decimal => r.ReadDecimal(),
            _ => throw new NotSupportedException($"Cannot load a {t}."),
        };

        Type TypeRef()
        {
            int id = r.ReadInt32();
            if (id >= 0) return types[id];
            string name = r.ReadString();
            // Resolve our own assembly directly: a game engine may load it in its own context.
            var t = Type.GetType(name, an => an.Name == typeof(World).Assembly.GetName().Name ? typeof(World).Assembly : Assembly.Load(an), null, true)!;
            types.Add(t);
            return t;
        }

        object Content(Type t)
        {
            if (t == typeof(string))
            {
                string s = r.ReadString();
                ids.Add(s);
                return s;
            }
            if (t.IsValueType) return Inline(t);
            if (t.IsArray)
            {
                var et = t.GetElementType()!;
                var arr = Array.CreateInstance(et, r.ReadInt32());
                ids.Add(arr);
                if (et.IsPrimitive)
                {
                    var bytes = r.ReadBytes(Buffer.ByteLength(arr));
                    Buffer.BlockCopy(bytes, 0, arr, 0, bytes.Length);
                }
                else for (int i = 0; i < arr.Length; i++) arr.SetValue(Value(et), i);
                return arr;
            }
            if (Rebuilt(t))
            {
                var o = Activator.CreateInstance(t)!;
                ids.Add(o);
                var args = t.GetGenericArguments();
                int n = r.ReadInt32();
                if (o is IDictionary d)
                    for (int i = 0; i < n; i++) { var k = Value(args[0])!; d.Add(k, Value(args[1])); }
                else
                {
                    var add = t.GetMethod("Add")!;
                    for (int i = 0; i < n; i++) add.Invoke(o, [Value(args[0])]);
                }
                return o;
            }
            object obj = RuntimeHelpers.GetUninitializedObject(t);
            ids.Add(obj);
            foreach (var f in FieldsOf(t)) f.SetValue(obj, Value(f.FieldType));
            return obj;
        }
    }
}
