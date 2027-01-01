// SPDX-License-Identifier: MIT
// Connects the engine to Windows: a low-level keyboard hook in, SendInput out. Keys are never stored or logged.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Rk71
{
    public sealed class InputHook : IDisposable
    {
        const int Tag = 0x524B3731;
        readonly Thread thread;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly Queue<Action> work = new Queue<Action>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        uint threadId; IntPtr hook; HookProc proc; Engine engine; bool installed;
        Action<byte, bool> capture;
        bool lshift, rshift;

        /// <summary>Raised on the hook thread when both Shift keys and Esc turn the functions off.</summary>
        public Action PanicOff = delegate { };
        public string Error { get; private set; }

        public InputHook()
        {
            thread = new Thread(Run); thread.IsBackground = true; thread.Name = "Keyboard hook"; thread.Priority = ThreadPriority.Highest;
            thread.Start(); ready.WaitOne();
        }

        /// <summary>Null settings, or settings that are off, remove the hook.</summary>
        public void Configure(SoftSettings s)
        {
            Post(delegate
            {
                if (engine != null) { engine.Reset(); engine = null; }
                if (s != null && s.Enabled) engine = new Engine(new SendInputSink(), s);
                Install();
            });
        }

        /// <summary>While set, every key goes to the handler and to nothing else. Called on the hook thread.</summary>
        public void Capture(Action<byte, bool> handler)
        {
            Post(delegate { if (engine != null) engine.Reset(); capture = handler; Install(); });
        }

        void Install()
        {
            bool want = engine != null || capture != null;
            if (want == installed) return;
            if (want)
            {
                hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
                Error = hook == IntPtr.Zero ? "Windows refused the keyboard hook (error " + Marshal.GetLastWin32Error() + ")." : null;
                installed = hook != IntPtr.Zero;
            }
            else { UnhookWindowsHookEx(hook); installed = false; }
        }

        void Post(Action a) { lock (work) work.Enqueue(a); PostThreadMessage(threadId, 0x400, IntPtr.Zero, IntPtr.Zero); }

        void Run()
        {
            proc = OnHook; threadId = GetCurrentThreadId();
            Msg m; PeekMessage(out m, IntPtr.Zero, 0, 0, 0);
            SetTimer(IntPtr.Zero, IntPtr.Zero, 10, IntPtr.Zero);
            ready.Set();
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
            {
                if (m.Message == 0x113) { if (engine != null && engine.Busy) engine.Tick(clock.ElapsedMilliseconds); }
                else if (m.Message == 0x400) { Action a; lock (work) a = work.Count > 0 ? work.Dequeue() : null; if (a != null) a(); }
            }
            if (engine != null) engine.Reset();
            if (installed) UnhookWindowsHookEx(hook);
        }

        IntPtr OnHook(int code, IntPtr w, ref KbdHook k)
        {
            // Other programs' synthetic keys, and our own, are left alone.
            if (code == 0 && (k.Flags & 0x10) == 0)
            {
                // Windows marks Right Shift as extended, and adds fake Shift and Ctrl keys with scan codes above FF.
                byte u = k.Vk == 0x13 ? (byte)0x48 : k.Scan > 0xFF ? (byte)0 : Usages.FromScan((int)k.Scan, (k.Flags & 1) != 0 && k.Scan != 0x36);
                bool down = (k.Flags & 0x80) == 0;
                if (u != 0)
                {
                    if (u == 0xE1) lshift = down; if (u == 0xE5) rshift = down;
                    if (capture != null) { try { capture(u, down); } catch (Exception) { } return new IntPtr(1); }
                    if (engine != null && down && u == 0x29 && lshift && rshift)
                    {
                        engine.Reset(); engine = null; Post(Install); ThreadPool.QueueUserWorkItem(delegate { PanicOff(); });
                        return new IntPtr(1);
                    }
                    if (engine != null && engine.OnKey(u, down, clock.ElapsedMilliseconds)) return new IntPtr(1);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, w, ref k);
        }

        public void Dispose()
        {
            PostThreadMessage(threadId, 0x12, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
        }

        sealed class SendInputSink : ISink
        {
            static void Send(params Input[] i) { SendInput(i.Length, i, Marshal.SizeOf(typeof(Input))); }

            static Input Kb(ushort vk, ushort scan, uint flags)
            {
                Input i = new Input(); i.Type = 1; i.U.Key.Vk = vk; i.U.Key.Scan = scan; i.U.Key.Flags = flags; i.U.Key.Extra = new IntPtr(Tag); return i;
            }

            static Input Ms(int dx, int dy, int data, uint flags)
            {
                Input i = new Input(); i.Type = 0; i.U.Mouse.Dx = dx; i.U.Mouse.Dy = dy; i.U.Mouse.Data = data; i.U.Mouse.Flags = flags; i.U.Mouse.Extra = new IntPtr(Tag); return i;
            }

            public void Key(byte usage, bool down)
            {
                Usages.Entry e = Usages.Get(usage); if (e == null) return;
                uint up = down ? 0u : 2u;
                // Pause has no usable scan code of its own.
                if (usage == 0x48) { Send(Kb(0x13, 0, up)); return; }
                Send(Kb(0, e.Scan, 8u | up | (e.Extended ? 1u : 0u)));
            }

            public void Text(string text)
            {
                List<Input> all = new List<Input>();
                foreach (char c in text.Replace("\r\n", "\n"))
                {
                    if (c == '\n') { all.Add(Kb(0x0D, 0, 0)); all.Add(Kb(0x0D, 0, 2)); continue; }
                    all.Add(Kb(0, c, 4)); all.Add(Kb(0, c, 6));
                }
                if (all.Count > 0) Send(all.ToArray());
            }

            public void MouseButton(int b, bool down)
            {
                uint[] on = { 0x2, 0x8, 0x20, 0x80, 0x80 }; uint f = on[b - 1];
                Send(Ms(0, 0, b == 4 ? 1 : b == 5 ? 2 : 0, down ? f : f << 1));
            }

            public void MouseMove(int dx, int dy) { Send(Ms(dx, dy, 0, 1)); }
            public void Wheel(int v, int h) { if (v != 0) Send(Ms(0, 0, v, 0x800)); if (h != 0) Send(Ms(0, 0, h, 0x1000)); }

            public void Media(int usage)
            {
                ushort vk = usage == 0xCD ? (ushort)0xB3 : usage == 0xB7 ? (ushort)0xB2 : usage == 0xB5 ? (ushort)0xB0 : usage == 0xB6 ? (ushort)0xB1
                    : usage == 0xE9 ? (ushort)0xAF : usage == 0xEA ? (ushort)0xAE : usage == 0xE2 ? (ushort)0xAD : (ushort)0;
                if (vk != 0) Send(Kb(vk, 0, 1), Kb(vk, 0, 3));
            }
        }

        delegate IntPtr HookProc(int code, IntPtr w, ref KbdHook k);
        [StructLayout(LayoutKind.Sequential)] struct KbdHook { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int Dx, Dy, Data; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] struct Union { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }
        [StructLayout(LayoutKind.Sequential)] struct Input { public int Type; public Union U; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, ref KbdHook k);
        [DllImport("user32.dll")] static extern int GetMessage(out Msg m, IntPtr w, uint a, uint b);
        [DllImport("user32.dll")] static extern bool PeekMessage(out Msg m, IntPtr w, uint a, uint b, uint remove);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr w, IntPtr id, uint ms, IntPtr f);
        [DllImport("user32.dll", SetLastError = true)] static extern int SendInput(int n, Input[] i, int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    }
}
