using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Utilo.Addons.Prateleira
{
    /// <summary>
    /// Percebe a chacoalhada do mouse enquanto o botão esquerdo está apertado (arrastando alguma coisa):
    /// várias idas e voltas rápidas para os lados. Roda num gancho de baixo nível, numa linha própria.
    /// </summary>
    public sealed class MouseShake : IDisposable
    {
        public event Action<int, int> Shaken;   // x, y da tela
        public event Action Released;           // soltou o botão esquerdo

        readonly HookProc _proc;
        IntPtr _hook;
        bool _down, _fired, _dragging;
        int _startX, _startY, _lastX, _dir, _extreme;
        readonly List<long> _turns = new();
        public int Strength = 1;

        public MouseShake()
        {
            _proc = Callback;
            _hook = SetWindowsHookEx(14 /*WH_MOUSE_LL*/, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) Shell.Log("gancho do mouse falhou: " + Marshal.GetLastWin32Error());
        }

        IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                    switch (wParam.ToInt32())
                    {
                        case 0x201: // WM_LBUTTONDOWN
                            _down = true; _fired = false; _dragging = false;
                            _startX = _lastX = _extreme = _turnX = info.pt.X; _startY = info.pt.Y; _dir = 0; _turns.Clear();
                            break;
                        case 0x202: // WM_LBUTTONUP
                            if (_down) { _down = false; if (_fired) Released?.Invoke(); }
                            break;
                        case 0x200: // WM_MOUSEMOVE
                            if (_down && !_fired) OnMove(info.pt.X, info.pt.Y);
                            break;
                    }
                }
                catch (Exception ex) { Shell.Log("gancho do mouse: " + ex.Message); }
            }
            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        void OnMove(int x, int y)
        {
            if (!_dragging)
            {
                if (Math.Abs(x - _startX) < 12 && Math.Abs(y - _startY) < 12) return;
                _dragging = true;
            }
            // leve: 3 viradas de 25 px; média: 4 de 35 px; forte: 5 de 50 px; tudo em menos de 0,8 s
            int amp = Strength switch { 0 => 25, 2 => 50, _ => 35 };
            int need = Strength switch { 0 => 3, 2 => 5, _ => 4 };
            int dx = x - _lastX;
            _lastX = x;
            if (dx == 0) return;
            int d = Math.Sign(dx);
            if (_dir == 0) { _dir = d; _extreme = x; return; }
            if (d == _dir) { _extreme = x; return; }
            // mudou de lado: só conta se andou o bastante desde a última ponta
            if (Math.Abs(x - _extreme) < 4) return;
            long now = Environment.TickCount64;
            if (Math.Abs(_extreme - _turnX) >= amp)
            {
                _turns.Add(now);
                _turnX = _extreme;
            }
            _dir = d; _extreme = x;
            _turns.RemoveAll(t => now - t > 800);
            if (_turns.Count >= need)
            {
                _fired = true;
                _turns.Clear();
                Shaken?.Invoke(x, y);
            }
        }
        int _turnX;

        public void Dispose()
        {
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    }
}
