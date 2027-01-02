using System.Buffers.Binary;
using System.Text;

namespace Pokemulator.Core.Nds;

/// <summary>
/// Reads the files and programs inside a DS game. The DS never shows its card as memory, so the tracker has to get
/// names and tables from the player's ROM file itself.
/// </summary>
internal sealed class NdsRom : IDisposable
{
    /// <summary>Where the main program of every Gen 4 game is loaded.</summary>
    public const uint ProgramStart = 0x02000000;

    private const int HeaderSize = 0x200;

    private readonly Stream _stream;
    private readonly byte[] _header = new byte[HeaderSize];
    private readonly Dictionary<string, int> _fileIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly byte[] _files; // The start and end of every file.

    public NdsRom(Stream stream)
    {
        _stream = stream;
        _stream.Position = 0;
        _stream.ReadExactly(_header);
        _files = Read(Word(0x48), Word(0x4C));
        ReadNames(Read(Word(0x40), Word(0x44)));
    }

    /// <summary>The four letters that say which game this is.</summary>
    public string GameCode => Encoding.ASCII.GetString(_header, 0x0C, 4);

    public int Revision => _header[0x1E];

    /// <summary>Where the main program is loaded, which is a little later in the Gen 5 games.</summary>
    public uint ProgramAddress => BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(0x28));

    /// <summary>The main program, as it is in memory at <see cref="ProgramAddress"/>.</summary>
    public byte[] ReadProgram()
    {
        int offset = Word(0x20), size = Word(0x2C);
        byte[] program = Read(offset, size);

        // A few words after the program point to its own description, which says where the compressed part ends.
        // The Gen 5 games leave those out, but the description ends with the same mark.
        const uint mark = 0xDEC00621;
        const int compressedEnd = 0x14, markInDescription = 0x1C;
        byte[] footer = Read(offset + size, 12), markBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(markBytes, mark);
        int description = footer.AsSpan().StartsWith(markBytes)
            ? BinaryPrimitives.ReadInt32LittleEndian(footer.AsSpan(4))
            : program.AsSpan().IndexOf(markBytes) - markInDescription;
        if (description < 0 || description + compressedEnd + 4 > program.Length)
            return program;
        uint end = BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(description + compressedEnd));
        if (end == 0)
            return program;
        int length = (int)(end - ProgramAddress);
        return length > 0 && length <= program.Length ? BackwardsCompression.Expand(program.AsSpan(0, length)) : program;
    }

    /// <summary>One of the pieces of program the game swaps in and out, and where it goes in memory.</summary>
    public (uint Address, byte[] Code) ReadOverlay(int number)
    {
        const int entrySize = 32;
        if (number < 0 || (number + 1) * entrySize > Word(0x54))
            throw new InvalidDataException($"The game has no overlay {number}.");
        byte[] entry = Read(Word(0x50) + number * entrySize, entrySize);
        uint address = BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(4));
        byte[] code = ReadFile(BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(24)));
        bool compressed = (entry[31] & 1) != 0;
        return (address, compressed ? BackwardsCompression.Expand(code) : code);
    }

    public bool HasFile(string path) => _fileIds.ContainsKey(path);

    public byte[] ReadFile(string path) =>
        _fileIds.TryGetValue(path, out int id) ? ReadFile(id) : throw new InvalidDataException($"The game has no file '{path}'.");

    public Archive ReadArchive(string path) => new(ReadFile(path));

    /// <summary>The same for a big archive, whose files are read one at a time.</summary>
    public ArchiveFile OpenArchive(string path)
    {
        if (!_fileIds.TryGetValue(path, out int id))
            throw new InvalidDataException($"The game has no file '{path}'.");
        (int start, int length) = PlaceOf(id);
        return new ArchiveFile((offset, size) => offset >= 0 && size >= 0 && (long)offset + size <= length
            ? Read(start + offset, size) : throw new InvalidDataException("One of the game's archives is damaged."));
    }

    public void Dispose() => _stream.Dispose();

    private byte[] ReadFile(int id)
    {
        (int start, int length) = PlaceOf(id);
        return Read(start, length);
    }

    private (int Start, int Length) PlaceOf(int id)
    {
        if (id < 0 || (id + 1) * 8 > _files.Length)
            throw new InvalidDataException("The game's list of files is damaged.");
        int start = BinaryPrimitives.ReadInt32LittleEndian(_files.AsSpan(id * 8));
        int end = BinaryPrimitives.ReadInt32LittleEndian(_files.AsSpan(id * 8 + 4));
        return (start, end - start);
    }

    private int Word(int offset) => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(offset));

    private byte[] Read(int offset, int length)
    {
        if (offset < 0 || length < 0 || (long)offset + length > _stream.Length)
            throw new InvalidDataException("The game file is damaged or cut short.");
        var data = new byte[length];
        _stream.Position = offset;
        _stream.ReadExactly(data);
        return data;
    }

    private void ReadNames(byte[] table)
    {
        const int root = 0xF000, folderMask = 0x0FFF, entrySize = 8;
        int folders = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(6));
        var paths = new string?[folders];
        paths[0] = "";
        var waiting = new Queue<int>([0]);
        while (waiting.TryDequeue(out int folder))
        {
            ReadOnlySpan<byte> entry = table.AsSpan(folder * entrySize);
            int at = BinaryPrimitives.ReadInt32LittleEndian(entry), id = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
            for (int kind = table[at++]; kind != 0; kind = table[at++])
            {
                int length = kind & 0x7F;
                string path = paths[folder] + Encoding.ASCII.GetString(table, at, length);
                at += length;
                if (kind < 0x80)
                {
                    _fileIds[path] = id++;
                    continue;
                }
                int inner = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(at)) & folderMask;
                at += 2;
                if (inner >= folders || paths[inner] is not null)
                    throw new InvalidDataException($"The game's folders are damaged at {root + folder:X}.");
                paths[inner] = path + "/";
                waiting.Enqueue(inner);
            }
        }
    }
}

/// <summary>One file that holds many numbered ones, which is how the DS Pokemon games keep nearly everything.</summary>
internal sealed class Archive
{
    private readonly byte[] _data;
    private readonly int _entries;
    private readonly int _contents;

    public Archive(byte[] data)
    {
        const int headerSize = 16, sectionHeader = 8;
        _data = data;
        if (data.Length < headerSize || !data.AsSpan(0, 4).SequenceEqual("NARC"u8))
            throw new InvalidDataException("One of the game's archives is damaged.");
        int names = headerSize + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(headerSize + 4));
        int contents = names + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(names + 4));
        Count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(headerSize + sectionHeader));
        _entries = headerSize + sectionHeader + 4;
        _contents = contents + sectionHeader;
    }

    public int Count { get; }

    public ReadOnlySpan<byte> this[int index]
    {
        get
        {
            if ((uint)index >= Count)
                return [];
            int start = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_entries + index * 8));
            int end = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_entries + index * 8 + 4));
            return _data.AsSpan(_contents + start, end - start);
        }
    }
}

/// <summary>An <see cref="Archive"/> that stays in the game file, for those too big to keep in memory.</summary>
internal sealed class ArchiveFile
{
    private const int HeaderSize = 16, SectionHeader = 8;

    private readonly Func<int, int, byte[]> _read;
    private readonly byte[] _entries;
    private readonly int _contents;

    /// <param name="read">Gives so many bytes from a place in the archive.</param>
    public ArchiveFile(Func<int, int, byte[]> read)
    {
        _read = read;
        byte[] start = read(0, HeaderSize + SectionHeader + 4);
        if (!start.AsSpan(0, 4).SequenceEqual("NARC"u8))
            throw new InvalidDataException("One of the game's archives is damaged.");
        int names = HeaderSize + BinaryPrimitives.ReadInt32LittleEndian(start.AsSpan(HeaderSize + 4));
        _entries = read(start.Length, BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(HeaderSize + SectionHeader)) * 8);
        _contents = names + BinaryPrimitives.ReadInt32LittleEndian(read(names + 4, 4)) + SectionHeader;
    }

    public byte[] this[int index]
    {
        get
        {
            if (index < 0 || (index + 1) * 8 > _entries.Length)
                return [];
            int start = BinaryPrimitives.ReadInt32LittleEndian(_entries.AsSpan(index * 8));
            return _read(_contents + start, BinaryPrimitives.ReadInt32LittleEndian(_entries.AsSpan(index * 8 + 4)) - start);
        }
    }
}

/// <summary>The DS's compression for programs, which works from the end to the start so that it can expand in place.</summary>
internal static class BackwardsCompression
{
    public static byte[] Expand(ReadOnlySpan<byte> packed)
    {
        const int footerSize = 8;
        if (packed.Length < footerSize)
            return packed.ToArray();
        uint sizes = BinaryPrimitives.ReadUInt32LittleEndian(packed[^footerSize..]);
        int growth = BinaryPrimitives.ReadInt32LittleEndian(packed[^4..]);
        int length = (int)(sizes & 0xFFFFFF), footer = (int)(sizes >> 24);
        if (growth <= 0 || length > packed.Length || footer < footerSize || footer > length)
            return packed.ToArray();

        var result = new byte[packed.Length + growth];
        int stop = packed.Length - length; // Everything before this is stored as it is.
        packed[..stop].CopyTo(result);
        int from = packed.Length - footer, to = result.Length;
        while (to > stop)
        {
            if (from <= stop)
                throw new InvalidDataException("One of the game's programs is damaged.");
            int flags = packed[--from];
            for (int bit = 0x80; bit != 0 && to > stop; bit >>= 1)
            {
                if ((flags & bit) == 0)
                {
                    result[--to] = packed[--from];
                    continue;
                }
                int high = packed[--from], low = packed[--from];
                int count = (high >> 4) + 3, distance = ((high & 0xF) << 8 | low) + 3;
                for (int i = 0; i < count && to > stop; i++)
                {
                    to--;
                    result[to] = result[to + distance];
                }
            }
        }
        return result;
    }
}
