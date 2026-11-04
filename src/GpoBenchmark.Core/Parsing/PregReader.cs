using System.Text;

namespace GpoBenchmark.Core.Parsing;

/// <summary>Minimal PReg (registry.pol) reader. Format: 'PReg' + uint32 version(1), then [key;value;type;size;data].</summary>
public static class PregReader
{
    public static readonly Dictionary<uint, string> Types = new()
    {
        [0] = "REG_NONE", [1] = "REG_SZ", [2] = "REG_EXPAND_SZ", [3] = "REG_BINARY",
        [4] = "REG_DWORD", [5] = "REG_DWORD_BIG_ENDIAN", [7] = "REG_MULTI_SZ", [11] = "REG_QWORD"
    };

    public readonly record struct Entry(string Key, string Value, uint Type, byte[] Data);

    public static List<Entry> Read(string path) => Read(File.ReadAllBytes(path));

    public static List<Entry> Read(byte[] b)
    {
        if (b.Length < 8 || Encoding.ASCII.GetString(b, 0, 4) != "PReg" || BitConverter.ToUInt32(b, 4) != 1)
            throw new InvalidDataException("bad PReg header");
        var outList = new List<Entry>();
        int i = 8;
        while (i < b.Length)
        {
            ExpectChar(b, ref i, '[');
            var key = ReadStr(b, ref i);
            ExpectChar(b, ref i, ';');
            var val = ReadStr(b, ref i);
            ExpectChar(b, ref i, ';');
            uint typ = BitConverter.ToUInt32(b, i); i += 4;
            ExpectChar(b, ref i, ';');
            uint size = BitConverter.ToUInt32(b, i); i += 4;
            ExpectChar(b, ref i, ';');
            var data = new byte[size];
            Buffer.BlockCopy(b, i, data, 0, (int)size); i += (int)size;
            ExpectChar(b, ref i, ']');
            outList.Add(new Entry(key, val, typ, data));
        }
        return outList;
    }

    public static string Decode(uint typ, byte[] data)
    {
        if (typ == 4 && data.Length == 4) return BitConverter.ToUInt32(data, 0).ToString();
        if (typ == 11 && data.Length == 8) return BitConverter.ToUInt64(data, 0).ToString();
        if (typ is 1 or 2) return Encoding.Unicode.GetString(data).TrimEnd('\0');
        if (typ == 7)
        {
            var s = Encoding.Unicode.GetString(data);
            return string.Join(",", s.Split('\0', StringSplitOptions.RemoveEmptyEntries));
        }
        return Convert.ToHexString(data).ToLowerInvariant();
    }

    static void ExpectChar(byte[] b, ref int i, char c)
    {
        var expect = Encoding.Unicode.GetBytes(new[] { c });
        if (i + 1 >= b.Length || b[i] != expect[0] || b[i + 1] != expect[1])
            throw new InvalidDataException($"expected '{c}' at {i}");
        i += 2;
    }

    static string ReadStr(byte[] b, ref int i)
    {
        int j = i;
        while (j + 1 < b.Length && !(b[j] == 0 && b[j + 1] == 0)) j += 2;
        var s = Encoding.Unicode.GetString(b, i, j - i);
        i = j + 2;
        return s;
    }
}
