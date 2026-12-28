using System.Numerics;
using System.Text;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Pure-C# reader for Havok Binary Tagfiles (magic 0xCAB00D1E 0xD011FACE, version 3)
/// embedded in FFXIV .sklb skeletons and .pap animation files.
/// Zero native DLL dependencies.
/// </summary>
public sealed class HavokTagfileReader
{
    public sealed class HkFieldDef
    {
        public required string Name { get; init; }
        public required int TypeFlags { get; init; }
        public int BaseType => TypeFlags & 0x0F;
        public bool IsArray => (TypeFlags & 0x10) != 0;
        public bool IsTuple => (TypeFlags & 0x20) != 0;
        public int TupleSize { get; init; }
        public string? StructClassName { get; init; }
    }

    public sealed class HkClassDef
    {
        public required string Name { get; init; }
        public int Version { get; init; }
        public int ParentIndex { get; init; }
        public List<HkFieldDef> OwnFields { get; } = new();
        public List<HkFieldDef> AllFields { get; } = new();
    }

    public sealed class HkObject
    {
        public required HkClassDef Class { get; init; }
        public Dictionary<string, object?> Fields { get; } = new(StringComparer.Ordinal);

        public T? Get<T>(string field) => Fields.TryGetValue(field, out var v) && v is T t ? t : default;
    }

    private const int TYPE_VOID = 0;
    private const int TYPE_BYTE = 1;
    private const int TYPE_INT = 2;
    private const int TYPE_FLOAT = 3;
    private const int TYPE_VEC4 = 4;
    private const int TYPE_VEC8 = 5;
    private const int TYPE_VEC12 = 6;
    private const int TYPE_VEC16 = 7;
    private const int TYPE_OBJECT = 8;
    private const int TYPE_STRUCT = 9;
    private const int TYPE_CSTRING = 10;
    private const int TYPE_ARRAY_FLAG = 0x10;
    private const int TYPE_TUPLE_FLAG = 0x20;

    private const int TAG_FILE_INFO = 1;
    private const int TAG_METADATA = 2;
    private const int TAG_OBJECT = 3;
    private const int TAG_OBJECT_REMEMBER = 4;
    private const int TAG_OBJECT_BACKREF = 5;
    private const int TAG_OBJECT_NULL = 6;
    private const int TAG_EOF = 7;

    private readonly byte[] _data;
    private int _pos;

    private readonly List<string> _stringCache = new();
    private readonly List<HkClassDef?> _classes = [null]; // 1-based
    private readonly List<HkObject?> _rememberedObjects = [null]; // 1-based
    private readonly List<HkObject> _allObjects = new();

    public HavokTagfileReader(byte[] data, int offset = 0)
    {
        _data = data;
        _pos = offset;
    }

    /// <summary>
    /// Resolves a 1-based Havok tagfile object reference ID (e.g. from hkaAnimationContainer.animations/bindings).
    /// </summary>
    public HkObject? GetRememberedObject(int id)
        => id > 0 && id < _rememberedObjects.Count ? _rememberedObjects[id] : null;

    public List<HkObject> ParseAll()
    {
        uint m1 = ReadUInt32();
        uint m2 = ReadUInt32();
        if (m1 != 0xCAB00D1Eu || m2 != 0xD011FACEu)
            throw new InvalidDataException($"Invalid Havok binary tagfile magic: 0x{m1:X8} 0x{m2:X8}");

        _stringCache.Clear();

        while (_pos < _data.Length)
        {
            int tag = ReadPackedInt();
            if (tag == TAG_EOF || tag == 0)
                break;

            switch (tag)
            {
                case TAG_FILE_INFO:
                {
                    int fileVer = ReadPackedInt(); // 3 in vanilla FFXIV, 5 in Havok 2014 (IVCS / YaS custom skeletons)
                    if (fileVer >= 5)
                        _ = ReadCachedString(); // SDK version string (e.g. "hk_2014.1.0-r1")
                    break;
                }
                case TAG_METADATA:
                    ReadClassDef();
                    break;
                case TAG_OBJECT:
                    ReadObjectBody(remember: false);
                    break;
                case TAG_OBJECT_REMEMBER:
                    ReadObjectBody(remember: true);
                    break;
                case TAG_OBJECT_BACKREF:
                    _ = ReadPackedInt();
                    break;
                case TAG_OBJECT_NULL:
                    break;
                default:
                    throw new InvalidDataException($"Unknown Havok tag {tag} at 0x{_pos:X}");
            }
        }

        return _allObjects;
    }

    private HkObject? ReadTaggedObject()
    {
        while (_pos < _data.Length)
        {
            int tag = ReadPackedInt();
            switch (tag)
            {
                case TAG_METADATA:
                    ReadClassDef();
                    continue;
                case TAG_OBJECT:
                    return ReadObjectBody(remember: false);
                case TAG_OBJECT_REMEMBER:
                    return ReadObjectBody(remember: true);
                case TAG_OBJECT_BACKREF:
                {
                    int idx = ReadPackedInt();
                    return idx > 0 && idx < _rememberedObjects.Count ? _rememberedObjects[idx] : null;
                }
                case TAG_OBJECT_NULL:
                    return null;
                case TAG_EOF:
                    return null;
                default:
                    throw new InvalidDataException($"Unexpected Havok object tag {tag} at 0x{_pos:X}");
            }
        }
        return null;
    }

    private void ReadClassDef()
    {
        string name = ReadCachedString() ?? string.Empty;
        int version = ReadPackedInt();
        int parentIdx = ReadPackedInt();
        int memberCount = ReadPackedInt();

        var cls = new HkClassDef
        {
            Name = name,
            Version = version,
            ParentIndex = parentIdx
        };

        if (parentIdx > 0 && parentIdx < _classes.Count && _classes[parentIdx] is { } parent)
            cls.AllFields.AddRange(parent.AllFields);

        for (int i = 0; i < memberCount; i++)
        {
            string fieldName = ReadCachedString() ?? string.Empty;
            int typeFlags = ReadPackedInt();
            int baseType = typeFlags & 0x0F;
            int tupleSize = (typeFlags & TYPE_TUPLE_FLAG) != 0 ? ReadPackedInt() : 0;
            string? structName = (baseType == TYPE_OBJECT || baseType == TYPE_STRUCT)
                ? ReadCachedString()
                : null;

            var f = new HkFieldDef
            {
                Name = fieldName,
                TypeFlags = typeFlags,
                TupleSize = tupleSize,
                StructClassName = structName
            };
            cls.OwnFields.Add(f);
            cls.AllFields.Add(f);
        }

        _classes.Add(cls);
    }

    private HkObject ReadObjectBody(bool remember)
    {
        int classIdx = ReadPackedInt();
        var cls = _classes[classIdx] ?? throw new InvalidDataException($"Invalid class index {classIdx} at 0x{_pos:X}");
        var obj = new HkObject { Class = cls };
        _allObjects.Add(obj);
        if (remember)
            _rememberedObjects.Add(obj);

        ReadStructFields(obj, cls);
        return obj;
    }

    private void ReadStructFields(HkObject obj, HkClassDef cls)
    {
        int fieldCount = cls.AllFields.Count;
        var bitfield = ReadBitfield(fieldCount);

        for (int i = 0; i < fieldCount; i++)
        {
            if (!bitfield[i])
                continue;

            var f = cls.AllFields[i];
            obj.Fields[f.Name] = ReadFieldValue(f);
        }
    }

    private object? ReadFieldValue(HkFieldDef f)
    {
        if (f.IsArray)
        {
            int count = ReadPackedInt();
            return ReadArrayValues(f, count);
        }

        if (f.IsTuple)
        {
            return ReadArrayValues(f, f.TupleSize);
        }

        return ReadSingleValue(f.BaseType, f.StructClassName);
    }

    private object? ReadArrayValues(HkFieldDef f, int count)
    {
        if (count <= 0)
            return Array.Empty<object>();

        switch (f.BaseType)
        {
            case TYPE_BYTE:
            {
                var arr = new byte[count];
                Buffer.BlockCopy(_data, _pos, arr, 0, count);
                _pos += count;
                return arr;
            }
            case TYPE_INT:
            {
                _ = ReadPackedInt(); // Havok Tagfile v3 int-array element size hint
                var arr = new int[count];
                for (int i = 0; i < count; i++) arr[i] = ReadPackedInt();
                return arr;
            }
            case TYPE_FLOAT:
            {
                var arr = new float[count];
                for (int i = 0; i < count; i++) arr[i] = ReadFloat();
                return arr;
            }
            case TYPE_VEC4:
            {
                var arr = new Vector4[count];
                for (int i = 0; i < count; i++) arr[i] = ReadVec4();
                return arr;
            }
            case TYPE_VEC12:
            {
                var arr = new float[count][];
                for (int i = 0; i < count; i++) arr[i] = ReadFloatArray(12);
                return arr;
            }
            case TYPE_CSTRING:
            {
                var arr = new string?[count];
                for (int i = 0; i < count; i++) arr[i] = ReadCachedString();
                return arr;
            }
            case TYPE_OBJECT:
            {
                var arr = new int[count];
                for (int i = 0; i < count; i++) arr[i] = ReadPackedInt();
                return arr;
            }
            case TYPE_STRUCT:
            {
                var cls = FindClassByName(f.StructClassName);
                int fieldCount = cls.AllFields.Count;
                var bitfield = ReadBitfield(fieldCount);
                var items = new HkObject[count];
                for (int i = 0; i < count; i++)
                    items[i] = new HkObject { Class = cls };

                for (int fi = 0; fi < fieldCount; fi++)
                {
                    if (!bitfield[fi]) continue;
                    var subField = cls.AllFields[fi];
                    if (!subField.IsArray && !subField.IsTuple && subField.BaseType == TYPE_INT)
                        _ = ReadPackedInt(); // SoA int column width hint
                    for (int i = 0; i < count; i++)
                        items[i].Fields[subField.Name] = ReadFieldValue(subField);
                }
                return items;
            }
            default:
            {
                var arr = new object?[count];
                for (int i = 0; i < count; i++)
                    arr[i] = ReadSingleValue(f.BaseType, f.StructClassName);
                return arr;
            }
        }
    }

    private object? ReadSingleValue(int baseType, string? structName)
    {
        return baseType switch
        {
            TYPE_VOID => null,
            TYPE_BYTE => _data[_pos++],
            TYPE_INT => ReadPackedInt(),
            TYPE_FLOAT => ReadFloat(),
            TYPE_VEC4 => ReadVec4(),
            TYPE_VEC8 => ReadFloatArray(8),
            TYPE_VEC12 => ReadFloatArray(12),
            TYPE_VEC16 => ReadFloatArray(16),
            TYPE_OBJECT => ReadPackedInt(),
            TYPE_STRUCT => ReadInlineStruct(structName),
            TYPE_CSTRING => ReadCachedString(),
            _ => throw new InvalidDataException($"Unknown Havok base type {baseType} at 0x{_pos:X}")
        };
    }

    private HkObject ReadInlineStruct(string? structName)
    {
        var cls = FindClassByName(structName);
        var obj = new HkObject { Class = cls };
        ReadStructFields(obj, cls);
        return obj;
    }

    private HkClassDef FindClassByName(string? name)
    {
        for (int i = _classes.Count - 1; i >= 1; i--)
        {
            if (_classes[i]?.Name == name)
                return _classes[i]!;
        }
        throw new InvalidDataException($"Havok struct class '{name}' not found at 0x{_pos:X}");
    }

    private bool[] ReadBitfield(int bitCount)
    {
        var result = new bool[bitCount];
        int byteCount = (bitCount + 7) / 8;
        int idx = 0;
        for (int b = 0; b < byteCount; b++)
        {
            byte val = _data[_pos++];
            for (int bit = 0; bit < 8 && idx < bitCount; bit++)
                result[idx++] = ((val >> bit) & 1) != 0;
        }
        return result;
    }

    private string? ReadCachedString()
    {
        int len = ReadPackedInt();
        if (len == -1) return null;
        if (len == 0) return string.Empty;
        if (len < -1)
        {
            int cacheIdx = (-len) - 2;
            return cacheIdx >= 0 && cacheIdx < _stringCache.Count ? _stringCache[cacheIdx] : string.Empty;
        }

        string s = Encoding.UTF8.GetString(_data, _pos, len);
        _pos += len;
        _stringCache.Add(s);
        return s;
    }

    private int ReadPackedInt()
    {
        byte b = _data[_pos++];
        bool neg = (b & 1) != 0;
        int val = (b >> 1) & 0x3F;
        int shift = 6;
        while ((b & 0x80) != 0)
        {
            b = _data[_pos++];
            val |= (b & 0x7F) << shift;
            shift += 7;
        }
        return neg ? -val : val;
    }

    private uint ReadUInt32()
    {
        uint v = BitConverter.ToUInt32(_data, _pos);
        _pos += 4;
        return v;
    }

    private float ReadFloat()
    {
        float v = BitConverter.ToSingle(_data, _pos);
        _pos += 4;
        return v;
    }

    private Vector4 ReadVec4() => new(ReadFloat(), ReadFloat(), ReadFloat(), ReadFloat());

    private float[] ReadFloatArray(int n)
    {
        var arr = new float[n];
        for (int i = 0; i < n; i++) arr[i] = ReadFloat();
        return arr;
    }
}
