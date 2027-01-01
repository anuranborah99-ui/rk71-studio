// SPDX-License-Identifier: MIT
// SONiX SN32F24x configuration protocol. See docs/PROTOCOL.md for the sources.
using System;
using System.Collections.Generic;

namespace Rk71
{
    public class KeyboardException : Exception { public KeyboardException(string m) : base(m) { } }

    /// <summary>
    /// A configuration table in the keyboard. The page counts were measured on an RK71 (0C45:8008, firmware 1.02) and are
    /// fixed here on purpose: the page after the macro table is firmware code, and the firmware may not check the count.
    /// Do not copy sizes from related keyboards; theirs has 47 to 49 macro pages.
    /// </summary>
    public sealed class Table
    {
        public readonly string Id, Title;
        public readonly byte ReadOp, WriteOp;
        public readonly int Pages;
        public readonly byte WriteArg;
        public readonly bool Apply;

        Table(string id, string title, byte read, byte write, int pages, byte arg, bool apply)
        { Id = id; Title = title; ReadOp = read; WriteOp = write; Pages = pages; WriteArg = arg; Apply = apply; }

        public int Size { get { return Pages * 64; } }

        public static readonly Table Info = new Table("info", "Device info", 0x05, 0, 2, 0, false);
        public static readonly Table Base = new Table("base", "Base layer", 0x10, 0x11, 10, 0, true);
        public static readonly Table Light = new Table("light", "Lighting", 0x12, 0x13, 18, 0, true);
        public static readonly Table Macros = new Table("macros", "Macros", 0x14, 0x15, 41, 0, false);
        public static readonly Table Options = new Table("options", "Options", 0x16, 0x17, 1, 1, false);

        public static readonly Table[] Config = { Base, Light, Macros, Options };

        public static Table Find(string id)
        {
            foreach (Table t in Config) if (t.Id == id) return t;
            return null;
        }

        /// <summary>Null when the bytes have the structure this table must have, otherwise what is wrong.</summary>
        public string Problem(byte[] d)
        {
            if (d == null) return "no data";
            if (d.Length != Size) return "wrong size";
            if (this == Light)
            {
                if (d[1088 + 14] != 0xAA || d[1088 + 15] != 0x55) return "the active effect has no end marker";
                for (int i = 0; i < 20; i++)
                    if (d[i * 16 + 14] != 0xAA || d[i * 16 + 15] != 0x55) return "effect " + (i + 1) + " has no end marker";
                return null;
            }
            if (this == Info) return null;
            return d[Size - 2] == 0xAA && d[Size - 1] == 0x55 ? null : "no end marker";
        }
    }

    public sealed class Keyboard : IDisposable
    {
        const int Gap = 35, SlowAnswer = 2000;
        readonly ITransport io;
        readonly object gate = new object();
        readonly HashSet<Table> readable = new HashSet<Table>();
        /// <summary>True while the keyboard may still be waiting for pages, when it would take a command for data.</summary>
        bool midWrite;
        public Action<string> Log = delegate { };

        public Keyboard(ITransport transport) { io = transport; }
        public ITransport Transport { get { return io; } }
        public void Dispose() { io.Dispose(); }

        /// <summary>A table can be written only after it was read with a valid checksum and structure.</summary>
        public bool CanWrite(Table t) { return readable.Contains(t); }

        static byte[] Packet(byte op, byte arg, int pages)
        {
            byte[] p = new byte[64];
            p[0] = 4; p[1] = op; p[2] = arg; p[8] = (byte)pages;
            return p;
        }

        static bool Echo(byte[] r, byte op) { return r[0] == 4 && r[1] == op; }

        byte[] Send(byte op, byte arg, int pages)
        {
            io.Set(Packet(op, arg, pages));
            io.Pause(Gap);
            return io.Get();
        }

        byte[] Command(byte op, byte arg, int pages)
        {
            byte[] r = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                r = Send(op, arg, pages);
                // Status 0 means "not ready yet": ask again without repeating the command.
                for (int wait = 0; wait < 5 && Echo(r, op) && r[3] == 0; wait++) { io.Pause(Gap); r = io.Get(); }
                if (Echo(r, op) && r[3] == 1) return r;
                io.Pause(Gap);
            }
            throw new KeyboardException(string.Format("The keyboard refused command {0:X2} (answer {1}).", op, Hex(r, 8)));
        }

        /// <summary>
        /// Sends a command that must not be repeated, and waits for a slow answer instead. A second write command could be stored
        /// as the first page, and a second end or apply command is refused although the first one worked.
        /// </summary>
        byte[] Once(byte op, byte arg, int pages)
        {
            byte[] r = Send(op, arg, pages);
            for (int waited = Gap; waited < SlowAnswer && Echo(r, op) && r[3] == 0; waited += Gap) { io.Pause(Gap); r = io.Get(); }
            if (Echo(r, op) && r[3] == 1) return r;
            if (Echo(r, op) && r[3] == 0xFF) midWrite = false;
            throw new KeyboardException(string.Format("The keyboard refused command {0:X2} (answer {1}).", op, Hex(r, 8)));
        }

        void CheckIdle()
        {
            if (midWrite) throw new KeyboardException("A write was interrupted. Unplug the keyboard, plug it in again, and check its settings.");
        }

        static int Sum(byte[] d, int n) { int s = 0; for (int i = 0; i < n; i++) s += d[i]; return s & 0xFFFF; }

        public byte[] Read(Table t)
        {
            lock (gate)
            {
                CheckIdle();
                Exception last = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try { return ReadOnce(t); }
                    catch (KeyboardException e) { last = e; Log("Read " + t.Title + ": " + e.Message); io.Pause(100); }
                }
                throw last;
            }
        }

        byte[] ReadOnce(Table t)
        {
            Command(0x18, 0, 0);
            io.Set(Packet(t.ReadOp, 0, t.Pages));
            io.Pause(Gap);
            byte[] data = new byte[t.Size];
            byte[] r = io.Get();
            // Some firmware answers the first read after power-on with an acknowledgement before the data.
            if (Echo(r, t.ReadOp) && r[8] == t.Pages)
            {
                if (r[3] != 1) { Close(); throw new KeyboardException("the keyboard does not offer this table"); }
                io.Pause(Gap); r = io.Get();
            }
            for (int i = 0; i < t.Pages; i++)
            {
                if (i > 0) { io.Pause(5); r = io.Get(); }
                Buffer.BlockCopy(r, 0, data, i * 64, 64);
            }
            io.Pause(Gap);
            byte[] end = Once(0x02, 0, 0);
            int sum = end[4] | end[5] << 8;
            if (sum != Sum(data, data.Length))
                throw new KeyboardException(string.Format("checksum mismatch (keyboard {0:X4}, received {1:X4})", sum, Sum(data, data.Length)));
            string bad = t.Problem(data);
            if (bad != null) throw new KeyboardException("unexpected contents: " + bad);
            readable.Add(t);
            return data;
        }

        void Close() { try { Send(0x02, 0, 0); } catch (KeyboardException) { } }

        /// <summary>Writes one whole table, checks the keyboard's checksum before applying it, and reads it back.</summary>
        public void Write(Table t, byte[] data)
        {
            lock (gate)
            {
                CheckIdle();
                if (t.WriteOp == 0) throw new KeyboardException(t.Title + " is read-only.");
                if (!CanWrite(t)) throw new KeyboardException(t.Title + " was not read from this keyboard, so it will not be written.");
                string bad = t.Problem(data);
                if (bad != null) throw new KeyboardException(t.Title + " was not sent: " + bad + ".");

                Command(t == Table.Macros ? (byte)0x19 : (byte)0x18, 0, 0);
                midWrite = true;
                Once(t.WriteOp, t.WriteArg, t.Pages);
                byte[] page = new byte[64];
                for (int i = 0; i < t.Pages; i++)
                {
                    Buffer.BlockCopy(data, i * 64, page, 0, 64);
                    io.Set(page);
                    io.Pause(Gap);
                }
                midWrite = false;
                io.Pause(t.Apply ? 0 : 200);
                byte[] end = Once(0x02, 0, 0);
                int sum = end[4] | end[5] << 8, mine = Sum(data, data.Length);
                if (sum != mine)
                    throw new KeyboardException(string.Format("{0} was not applied: checksum mismatch (keyboard {1:X4}, sent {2:X4}).", t.Title, sum, mine));
                if (t.Apply) { Once(0xF0, 0, 0); io.Pause(150); }

                byte[] back = Read(t);
                for (int i = 0; i < data.Length; i++)
                    if (back[i] != data[i]) throw new KeyboardException(string.Format("{0} reads back differently at byte {1}.", t.Title, i));
                Log("Wrote " + t.Title + " and verified it.");
            }
        }

        public static string Hex(byte[] d, int n)
        {
            return d == null ? "none" : BitConverter.ToString(d, 0, Math.Min(n, d.Length)).Replace('-', ' ');
        }
    }

    /// <summary>A keyboard in memory that follows the same protocol. Used by demo mode and the tests.</summary>
    public sealed class DemoTransport : ITransport
    {
        public readonly Dictionary<Table, byte[]> Flash = new Dictionary<Table, byte[]>();
        readonly Queue<byte[]> answers = new Queue<byte[]>();
        byte[] echo = new byte[64], staged;
        Table reading, writing; int at;
        public bool CorruptNextWrite;
        public int Commits;

        public DemoTransport()
        {
            Flash[Table.Info] = new byte[128];
            Buffer.BlockCopy(new byte[] { 0x40, 0x30, 0, 0, 0x45, 0x0C, 0x08, 0x80, 0x02, 0x01 }, 0, Flash[Table.Info], 0, 10);
            foreach (Table t in new[] { Table.Base, Table.Macros, Table.Options })
            {
                byte[] d = new byte[t.Size]; d[t.Size - 2] = 0xAA; d[t.Size - 1] = 0x55; Flash[t] = d;
            }
            Flash[Table.Light] = new Lighting().ToBytes();
        }

        public string Name { get { return "Demo keyboard"; } }
        public bool IsDemo { get { return true; } }
        public int Revision { get { return 0x0102; } }
        public void Pause(int ms) { }
        public void Dispose() { }

        public void Set(byte[] r)
        {
            if (writing != null && at < writing.Pages)
            {
                Buffer.BlockCopy(r, 0, staged, at * 64, 64);
                if (++at == writing.Pages && CorruptNextWrite) { staged[3] ^= 0x10; CorruptNextWrite = false; }
                return;
            }
            answers.Clear();
            echo = (byte[])r.Clone(); echo[3] = 1;
            byte op = r[1];
            if (op == 0x18 || op == 0x19) { reading = writing = null; return; }
            if (op == 0x02)
            {
                byte[] d = writing != null ? staged : reading != null ? Flash[reading] : new byte[0];
                int s = 0; foreach (byte b in d) s += b;
                echo[4] = (byte)s; echo[5] = (byte)(s >> 8);
                if (writing != null && !writing.Apply) Commit();
                return;
            }
            if (op == 0xF0) { if (writing != null) Commit(); return; }
            foreach (Table t in Flash.Keys)
            {
                if (op == t.ReadOp)
                {
                    reading = t;
                    for (int i = 0; i < t.Pages; i++) { byte[] p = new byte[64]; Buffer.BlockCopy(Flash[t], i * 64, p, 0, 64); answers.Enqueue(p); }
                    return;
                }
                if (op == t.WriteOp && t.WriteOp != 0) { writing = t; staged = new byte[t.Size]; at = 0; return; }
            }
            echo[3] = 0xFF;
        }

        void Commit() { Flash[writing] = staged; writing = null; Commits++; }
        public byte[] Get() { return answers.Count > 0 ? answers.Dequeue() : (byte[])echo.Clone(); }
    }
}
