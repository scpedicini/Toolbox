using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace KeyboardSystem
{
    public class KeyboardHook64 : IDisposable
    {

        public delegate void LocalKeyEventHandler(StandardKeys key, bool Shift, bool Ctrl, bool Alt);
        public event LocalKeyEventHandler KeyDown;
        public event LocalKeyEventHandler KeyUp;

        public delegate int CallbackDelegate(int Code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr SetWindowsHookEx(HookType hookType, CallbackDelegate lpfn, IntPtr hMod, uint dwThreadId);


        [DllImport("user32.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern bool UnhookWindowsHookEx(IntPtr idHook);

        [DllImport("user32.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int CallNextHookEx(IntPtr idHook, int nCode, IntPtr wParam, IntPtr lParam);


        [DllImport("kernel32.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern uint GetCurrentThreadId();

        public enum HookType : int
        {
            WH_JOURNALRECORD = 0,
            WH_JOURNALPLAYBACK = 1,
            WH_KEYBOARD = 2,
            WH_GETMESSAGE = 3,
            WH_CALLWNDPROC = 4,
            WH_CBT = 5,
            WH_SYSMSGFILTER = 6,
            WH_MOUSE = 7,
            WH_HARDWARE = 8,
            WH_DEBUG = 9,
            WH_SHELL = 10,
            WH_FOREGROUNDIDLE = 11,
            WH_CALLWNDPROCRET = 12,
            WH_KEYBOARD_LL = 13,
            WH_MOUSE_LL = 14
        }

        private IntPtr HookID = IntPtr.Zero;
        CallbackDelegate TheHookCB = null;

        //Start hook
        public KeyboardHook64()
        {
            TheHookCB = new CallbackDelegate(KeybHookProc);
            HookID = SetWindowsHookEx(HookType.WH_KEYBOARD_LL, TheHookCB, IntPtr.Zero, 0);
        }

        bool IsFinalized = false;
        ~KeyboardHook64()
        {
            if (!IsFinalized)
            {
                UnhookWindowsHookEx(HookID);
                IsFinalized = true;
            }
        }
        public void Dispose()
        {
            if (!IsFinalized)
            {
                UnhookWindowsHookEx(HookID);
                IsFinalized = true;
            }
        }

        //The listener that will trigger events
        private int KeybHookProc(int Code, IntPtr wParam, IntPtr lParam)
        {
            if (Code < 0)
            {
                return CallNextHookEx(HookID, Code, wParam, lParam);
            }

            try
            {

                KeyEvents kEvent = (KeyEvents)wParam;


                //Int32 vkCode = Marshal.ReadInt32((IntPtr)lParam); // Reads vkCode which is the first 32 bits where L points.
                int vkCode = Marshal.ReadInt32(lParam);
                // StandardKeys keyPressed = (StandardKeys)wParam.ToInt32();

                // TODO: KeyDown and KeyUp should be invoked asynchronously so that we don't block other global keyboard handlers
                if (kEvent != KeyEvents.KeyDown && kEvent != KeyEvents.KeyUp && kEvent != KeyEvents.SKeyDown && kEvent != KeyEvents.SKeyUp)
                {
                }
                if (kEvent == KeyEvents.KeyDown || kEvent == KeyEvents.SKeyDown)
                {
                    if (KeyDown != null) KeyDown((StandardKeys)vkCode, GetShiftPressed(), GetCtrlPressed(), GetAltPressed());
                }
                if (kEvent == KeyEvents.KeyUp || kEvent == KeyEvents.SKeyUp)
                {
                    if (KeyUp != null) KeyUp((StandardKeys)vkCode, GetShiftPressed(), GetCtrlPressed(), GetAltPressed());
                }

            }
            catch (Exception)
            {
                //Ignore all errors...
            }

            return CallNextHookEx(HookID, Code, wParam, lParam);

        }

        public enum KeyEvents
        {
            KeyDown = 0x0100,
            KeyUp = 0x0101,
            SKeyDown = 0x0104,
            SKeyUp = 0x0105
        }

        [DllImport("user32.dll")]
        static public extern short GetKeyState(StandardKeys nVirtKey);

        public static bool GetCapslock()
        {
            return Convert.ToBoolean(GetKeyState(StandardKeys.CapsLock)) & true;
        }
        public static bool GetNumlock()
        {
            return Convert.ToBoolean(GetKeyState(StandardKeys.NumLock)) & true;
        }
        public static bool GetScrollLock()
        {
            return Convert.ToBoolean(GetKeyState(StandardKeys.Scroll)) & true;
        }
        public static bool GetShiftPressed()
        {
            int state = GetKeyState(StandardKeys.ShiftKey);
            if (state > 1 || state < -1) return true;
            return false;
        }
        public static bool GetCtrlPressed()
        {
            int state = GetKeyState(StandardKeys.ControlKey);
            if (state > 1 || state < -1) return true;
            return false;
        }
        public static bool GetAltPressed()
        {
            int state = GetKeyState(StandardKeys.Menu);
            if (state > 1 || state < -1) return true;
            return false;
        }
    }
}
