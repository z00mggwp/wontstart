using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WontStart
{
    /// <summary>One DLL that a program asks for, with the functions it wants from it.</summary>
    public sealed class Import
    {
        public string Dll;
        public readonly List<string> Functions = new List<string>();
        public readonly List<int> Ordinals = new List<int>();
    }

    public enum FileKind { Program, Empty, NotAProgram, Dos, Windows16, Damaged }

    /// <summary>Reads the parts of a program file that Windows reads before it starts it. Never runs anything.</summary>
    public sealed class Pe
    {
        public const int X86 = 0x14c, X64 = 0x8664, Arm = 0x1c4, Arm64 = 0xaa64;

        public readonly string Path;
        public FileKind Kind = FileKind.Program;
        /// <summary>The first bytes tell what a file is that only looks like a program: "zip", "html" or null.</summary>
        public string LooksLike;
        public int Machine;
        public bool IsDll;
        public int Subsystem;
        public Version NeedsWindows = new Version(0, 0);
        /// <summary>"v2.0.50727" or "v4.0.30319" for programs of the .NET Framework, otherwise null.</summary>
        public string Clr;
        public bool ClrOnly32;
        public string Manifest;
        public readonly List<Import> Imports = new List<Import>();

        private struct Section { public uint Va, Size, Raw, RawSize; }

        private readonly BinaryReader _in;
        private readonly long _length;
        private Section[] _sections = new Section[0];
        private uint[] _rva = new uint[16], _size = new uint[16];
        private bool _wide;
        private HashSet<string> _names;
        private int _base, _count;

        public Pe(string path)
        {
            Path = path;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (_in = new BinaryReader(file))
            {
                _length = file.Length;
                try { Read(); }
                catch (EndOfStreamException) { Kind = FileKind.Damaged; }
                catch (IOException) { Kind = FileKind.Damaged; }
                catch (ArgumentException) { Kind = FileKind.Damaged; }
                catch (OverflowException) { Kind = FileKind.Damaged; }
            }
        }

        private void Go(long at)
        {
            if (at < 0 || at >= _length) throw new EndOfStreamException();
            _in.BaseStream.Position = at;
        }

        private void Read()
        {
            if (_length == 0) { Kind = FileKind.Empty; return; }
            var head = _in.ReadBytes(64);
            if (head.Length < 2 || head[0] != 'M' || head[1] != 'Z')
            {
                Kind = FileKind.NotAProgram;
                var text = Encoding.ASCII.GetString(head).TrimStart().ToLowerInvariant();
                if (text.StartsWith("pk")) LooksLike = "zip";
                else if (text.StartsWith("<!doctype") || text.StartsWith("<html")) LooksLike = "html";
                return;
            }
            if (head.Length < 64) { Kind = FileKind.Damaged; return; }
            uint start = BitConverter.ToUInt32(head, 60);
            if (start == 0) { Kind = FileKind.Dos; return; }
            if (start + 24 > _length) { Kind = BitConverter.ToUInt16(head, 24) < 64 ? FileKind.Dos : FileKind.Damaged; return; }
            Go(start);
            uint signature = _in.ReadUInt32();
            if ((signature & 0xffff) == 0x454e) { Kind = FileKind.Windows16; return; }
            if (signature != 0x4550) { Kind = FileKind.Dos; return; }
            Machine = _in.ReadUInt16();
            int sections = _in.ReadUInt16();
            _in.ReadBytes(12);
            int optional = _in.ReadUInt16();
            IsDll = (_in.ReadUInt16() & 0x2000) != 0;
            long at = start + 24;
            _wide = _in.ReadUInt16() == 0x20b;
            Go(at + 48);
            NeedsWindows = new Version(_in.ReadUInt16(), _in.ReadUInt16());
            Go(at + 68);
            Subsystem = _in.ReadUInt16();
            Go(at + (_wide ? 108 : 92));
            uint directories = Math.Min(16, _in.ReadUInt32());
            for (int i = 0; i < directories; i++) { _rva[i] = _in.ReadUInt32(); _size[i] = _in.ReadUInt32(); }
            Go(at + optional);
            _sections = new Section[sections];
            for (int i = 0; i < sections; i++)
            {
                _in.ReadBytes(8);
                _sections[i] = new Section { Size = _in.ReadUInt32(), Va = _in.ReadUInt32(), RawSize = _in.ReadUInt32(), Raw = _in.ReadUInt32() };
                _in.ReadBytes(16);
            }
            foreach (var s in _sections)
                if (s.RawSize > 0 && (long)s.Raw + s.RawSize > _length) { Kind = FileKind.Damaged; return; }
            ReadImports();
            ReadClr();
            ReadManifest();
            ReadExports();
        }

        private long Offset(uint rva)
        {
            foreach (var s in _sections)
                if (rva >= s.Va && rva < s.Va + Math.Max(s.Size, s.RawSize)) return s.Raw + (long)(rva - s.Va);
            if (_sections.Length == 0 || rva < _sections[0].Va) return rva;
            throw new EndOfStreamException();
        }

        private string Text(uint rva)
        {
            Go(Offset(rva));
            var bytes = new List<byte>();
            for (byte b; bytes.Count < 4096 && (b = _in.ReadByte()) != 0;) bytes.Add(b);
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        private void ReadImports()
        {
            if (_rva[1] == 0) return;
            for (uint i = 0; i < 4096; i++)
            {
                Go(Offset(_rva[1] + i * 20));
                uint lookup = _in.ReadUInt32();
                _in.ReadUInt64();
                uint name = _in.ReadUInt32(), table = _in.ReadUInt32();
                if (name == 0 || table == 0) return;
                var import = new Import { Dll = Text(name) };
                uint thunk = lookup != 0 ? lookup : table;
                for (uint n = 0; n < 65536; n++)
                {
                    Go(Offset(thunk + n * (_wide ? 8u : 4u)));
                    ulong value = _wide ? _in.ReadUInt64() : _in.ReadUInt32();
                    if (value == 0) break;
                    if ((value >> (_wide ? 63 : 31)) != 0) import.Ordinals.Add((int)(value & 0xffff));
                    else import.Functions.Add(Text((uint)value + 2));
                }
                Imports.Add(import);
            }
        }

        private void ReadClr()
        {
            if (_rva[14] == 0) return;
            Go(Offset(_rva[14]) + 8);
            uint metadata = _in.ReadUInt32();
            _in.ReadUInt32();
            uint flags = _in.ReadUInt32();
            ClrOnly32 = (flags & 2) != 0 && (flags & 0x20000) == 0;
            Go(Offset(metadata) + 12);
            int length = _in.ReadInt32();
            if (length <= 0 || length > 255) return;
            Clr = Encoding.UTF8.GetString(_in.ReadBytes(length)).TrimEnd('\0');
        }

        private void ReadManifest()
        {
            if (_rva[2] == 0) return;
            long root = Offset(_rva[2]);
            uint at = Child(root, 0, 24);
            for (int level = 0; level < 2 && at != 0; level++)
            {
                if ((at & 0x80000000) == 0) return;
                at = Child(root, at & 0x7fffffff, -1);
            }
            if (at == 0) return;
            Go(root + at);
            uint rva = _in.ReadUInt32(), size = _in.ReadUInt32();
            if (size == 0 || size > 1 << 20) return;
            Go(Offset(rva));
            Manifest = Encoding.UTF8.GetString(_in.ReadBytes((int)size));
        }

        /// <summary>The entry with this number in a resource folder, or the first one for -1.</summary>
        private uint Child(long root, uint folder, int id)
        {
            Go(root + folder + 12);
            int count = _in.ReadUInt16() + _in.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                uint name = _in.ReadUInt32(), at = _in.ReadUInt32();
                if (id < 0 || name == id) return at;
            }
            return 0;
        }

        private void ReadExports()
        {
            _names = new HashSet<string>(StringComparer.Ordinal);
            if (_rva[0] == 0) return;
            Go(Offset(_rva[0]) + 16);
            _base = _in.ReadInt32();
            _count = _in.ReadInt32();
            int names = _in.ReadInt32();
            _in.ReadUInt32();
            uint table = _in.ReadUInt32();
            if (names <= 0 || names > 1 << 20) return;
            Go(Offset(table));
            var at = new uint[names];
            for (int i = 0; i < names; i++) at[i] = _in.ReadUInt32();
            foreach (var rva in at) _names.Add(Text(rva));
        }

        public bool Exports(string function) { return _names != null && _names.Contains(function); }
        public bool Exports(int ordinal) { return ordinal >= _base && ordinal < _base + _count; }

        public static string Name(int machine)
        {
            return machine == X86 ? "32-bit" : machine == X64 ? "64-bit" : machine == Arm64 ? "ARM64" : machine == Arm ? "ARM" : "0x" + machine.ToString("x");
        }
    }
}
