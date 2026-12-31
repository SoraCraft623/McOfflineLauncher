using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace PixelSandbox2D.Core
{
    /// <summary>
    /// 与键盘语言布局和输入法无关的统一游戏按键动作。
    /// </summary>
    internal enum GameActionKey
    {
        None = 0,
        MoveLeft,
        MoveRight,
        MoveDown,
        Jump,
        Shift,
        ToggleInventory,
        TogglePause,
        Hotbar1,
        Hotbar2,
        Hotbar3,
        Hotbar4,
        Hotbar5,
        Hotbar6,
        Hotbar7,
        Hotbar8,
        Hotbar9
    }

    /// <summary>
    /// 各国输入法与多语言键盘布局兼容层：
    /// 1) 在游戏控件上禁用 IME 组合框，防止中/日/韩等输入法拦截 WASD/E 弹出候选窗；
    /// 2) 自动解包 Key.ImeProcessed / Key.DeadCharProcessed（兼容拉丁重音死键与外部 IME）；
    /// 3) 通过 Windows 硬件物理扫描码（PS/2 Set 1）映射主键位，确保多国键盘布局一致可用。
    /// </summary>
    internal static class InternationalInputMapper
    {
        private const uint MAPVK_VK_TO_VSC = 0;

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, IntPtr dwhkl);

        public static void ConfigureGameImeCompatibility(DependencyObject target)
        {
            if (target == null)
            {
                return;
            }

            InputMethod.SetIsInputMethodEnabled(target, false);
            InputMethod.SetPreferredImeState(target, InputMethodState.Off);
        }

        public static void SuppressActiveImeIfPossible()
        {
            try
            {
                InputMethod current = InputMethod.Current;
                if (current != null && current.ImeState != InputMethodState.Off)
                {
                    current.ImeState = InputMethodState.Off;
                }
            }
            catch
            {
                // 某些非交互或受限环境可能无活动 IME 上下文，安全忽略
            }
        }

        public static GameActionKey ResolveAction(KeyEventArgs e)
        {
            if (e == null)
            {
                return GameActionKey.None;
            }

            Key effectiveKey = ExtractEffectiveKey(e);
            return ResolveActionFromKey(effectiveKey);
        }

        public static Key ExtractEffectiveKey(KeyEventArgs e)
        {
            if (e.Key == Key.ImeProcessed && e.ImeProcessedKey != Key.None)
            {
                return e.ImeProcessedKey;
            }

            if (e.Key == Key.DeadCharProcessed && e.DeadCharProcessedKey != Key.None)
            {
                return e.DeadCharProcessedKey;
            }

            if (e.Key == Key.System && e.SystemKey != Key.None)
            {
                return e.SystemKey;
            }

            return e.Key;
        }

        public static GameActionKey ResolveActionFromKey(Key key)
        {
            switch (key)
            {
                case Key.Left: return GameActionKey.MoveLeft;
                case Key.Right: return GameActionKey.MoveRight;
                case Key.Down: return GameActionKey.MoveDown;
                case Key.Up:
                case Key.Space: return GameActionKey.Jump;
                case Key.Escape: return GameActionKey.TogglePause;
                case Key.LeftShift:
                case Key.RightShift: return GameActionKey.Shift;

                case Key.NumPad1: return GameActionKey.Hotbar1;
                case Key.NumPad2: return GameActionKey.Hotbar2;
                case Key.NumPad3: return GameActionKey.Hotbar3;
                case Key.NumPad4: return GameActionKey.Hotbar4;
                case Key.NumPad5: return GameActionKey.Hotbar5;
                case Key.NumPad6: return GameActionKey.Hotbar6;
                case Key.NumPad7: return GameActionKey.Hotbar7;
                case Key.NumPad8: return GameActionKey.Hotbar8;
                case Key.NumPad9: return GameActionKey.Hotbar9;
            }

            uint scanCode = TryGetPhysicalScanCode(key);
            if (scanCode != 0)
            {
                GameActionKey byScan = MapScanCode(scanCode);
                if (byScan != GameActionKey.None)
                {
                    return byScan;
                }
            }

            return MapLogicalKeyFallback(key);
        }

        public static GameActionKey MapScanCode(uint scanCode)
        {
            switch (scanCode)
            {
                case 0x01: return GameActionKey.TogglePause;     // Esc
                case 0x02: return GameActionKey.Hotbar1;         // Top row 1
                case 0x03: return GameActionKey.Hotbar2;         // Top row 2
                case 0x04: return GameActionKey.Hotbar3;         // Top row 3
                case 0x05: return GameActionKey.Hotbar4;         // Top row 4
                case 0x06: return GameActionKey.Hotbar5;         // Top row 5
                case 0x07: return GameActionKey.Hotbar6;         // Top row 6
                case 0x08: return GameActionKey.Hotbar7;         // Top row 7
                case 0x09: return GameActionKey.Hotbar8;         // Top row 8
                case 0x0A: return GameActionKey.Hotbar9;         // Top row 9

                case 0x11: return GameActionKey.Jump;            // Physical W
                case 0x12: return GameActionKey.ToggleInventory; // Physical E
                case 0x17: return GameActionKey.ToggleInventory; // Physical I
                case 0x19: return GameActionKey.TogglePause;     // Physical P
                case 0x1E: return GameActionKey.MoveLeft;        // Physical A
                case 0x1F: return GameActionKey.MoveDown;        // Physical S
                case 0x20: return GameActionKey.MoveRight;       // Physical D
                case 0x2A: return GameActionKey.Shift;           // Left Shift
                case 0x30: return GameActionKey.ToggleInventory; // Physical B
                case 0x36: return GameActionKey.Shift;           // Right Shift
                case 0x39: return GameActionKey.Jump;            // Space
                default: return GameActionKey.None;
            }
        }

        private static uint TryGetPhysicalScanCode(Key key)
        {
            try
            {
                int vk = KeyInterop.VirtualKeyFromKey(key);
                if (vk <= 0)
                {
                    return 0;
                }

                IntPtr hkl = GetKeyboardLayout(0);
                return MapVirtualKeyEx((uint)vk, MAPVK_VK_TO_VSC, hkl);
            }
            catch
            {
                return 0;
            }
        }

        private static GameActionKey MapLogicalKeyFallback(Key key)
        {
            switch (key)
            {
                case Key.A: return GameActionKey.MoveLeft;
                case Key.D: return GameActionKey.MoveRight;
                case Key.S: return GameActionKey.MoveDown;
                case Key.W: return GameActionKey.Jump;
                case Key.E:
                case Key.B:
                case Key.I: return GameActionKey.ToggleInventory;
                case Key.P: return GameActionKey.TogglePause;

                case Key.D1: return GameActionKey.Hotbar1;
                case Key.D2: return GameActionKey.Hotbar2;
                case Key.D3: return GameActionKey.Hotbar3;
                case Key.D4: return GameActionKey.Hotbar4;
                case Key.D5: return GameActionKey.Hotbar5;
                case Key.D6: return GameActionKey.Hotbar6;
                case Key.D7: return GameActionKey.Hotbar7;
                case Key.D8: return GameActionKey.Hotbar8;
                case Key.D9: return GameActionKey.Hotbar9;
                default: return GameActionKey.None;
            }
        }

        public static int GetHotbarIndex(GameActionKey action)
        {
            switch (action)
            {
                case GameActionKey.Hotbar1: return 0;
                case GameActionKey.Hotbar2: return 1;
                case GameActionKey.Hotbar3: return 2;
                case GameActionKey.Hotbar4: return 3;
                case GameActionKey.Hotbar5: return 4;
                case GameActionKey.Hotbar6: return 5;
                case GameActionKey.Hotbar7: return 6;
                case GameActionKey.Hotbar8: return 7;
                case GameActionKey.Hotbar9: return 8;
                default: return -1;
            }
        }
    }
}
