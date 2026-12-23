using System.Runtime.InteropServices;

namespace HITAPEX.Uninstaller;

/// <summary>
/// 自绘 Win32 卸载确认/结果窗口（无边框、深色品牌主题、GDI 绘制）。
/// 纯静态导入 + GDI，无动态/反射依赖，兼容 NativeAOT 保持轻量化（约 2MB 级）。
/// 三种模式：Confirm（确认卸载）、Result(成功)、Result(失败)、Info（未安装提示）。
/// </summary>
internal static class UninstallDialog
{
    private const int W = 480, H = 300;          // 设计尺寸（DIP，按 DPI 缩放）
    private const string ClassName = "HXPUninstallDlgW";

    private enum Mode { Confirm, Info, ResultOk, ResultFail }

    // 防止窗口过程委托在 RegisterClassExW 后被 GC 回收
    private static readonly WndProcDelegate _wndProc = WndProc;

    // 布局（设计坐标，绘制与命中共用）
    private static readonly RECT BtnCancel = new(130, 236, 234, 270);
    private static readonly RECT BtnPrimary = new(246, 236, 350, 270);
    private static readonly RECT BtnSingle = new(188, 236, 292, 270);   // 结果/信息页的"确定"
    private static readonly RECT CloseHit = new(W - 40, 8, W - 8, 40);

    private static int _dpi = 96;
    private static float _scale = 1.0f;

    private static Mode _mode;
    private static string _line1 = string.Empty;
    private static string _line2 = string.Empty;

    private static bool _hoverCancel, _hoverPrimary, _hoverClose;
    private static bool _pressedPrimary;
    private static bool _resultConfirmed;

    // ═══════════════════════════════════════════════════════════════
    // 对外入口
    // ═══════════════════════════════════════════════════════════════

    /// <summary>显示"确认卸载"对话框，返回 true 表示用户确认卸载</summary>
    public static bool Confirm(string question, string detail)
    {
        _mode = Mode.Confirm;
        _line1 = question;
        _line2 = detail;
        return RunLoop();
    }

    /// <summary>显示结果提示对话框（成功/失败）</summary>
    public static void ShowResult(bool ok)
    {
        _mode = ok ? Mode.ResultOk : Mode.ResultFail;
        _line1 = ok
            ? L("HITAPEX 已成功卸载。", "HITAPEX has been uninstalled successfully.")
            : L("卸载未能完整完成，可能有程序正在运行，请关闭后重试。",
                "Uninstall could not be completed; a program may still be running. Close it and retry.");
        _line2 = string.Empty;
        RunLoop();
    }

    public static void ShowInfo(string message)
    {
        _mode = Mode.Info;
        _line1 = string.Empty;
        _line2 = message;
        RunLoop();
    }

    // ═══════════════════════════════════════════════════════════════
    // 窗口生命周期
    // ═══════════════════════════════════════════════════════════════

    private static bool RunLoop()
    {
        _resultConfirmed = false;
        _hoverCancel = _hoverPrimary = _hoverClose = false;

        var wc = new WNDCLASSEXW
        {
            cbSize = Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = _wndProc,
            hInstance = GetModuleHandleW(null),
            hCursor = LoadCursorW(IntPtr.Zero, (IntPtr)32512 /*IDC_ARROW*/),
            hbrBackground = IntPtr.Zero,
            lpszClassName = ClassName,
            style = 0
        };

        if (RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410 /*ERROR_CLASS_ALREADY_EXISTS*/)
        {
            Program.WriteLog($"RunLoop: RegisterClassExW failed, err={Marshal.GetLastWin32Error()}");
            return FallbackMessageBox();
        }

        var hdcScreen = GetDC(IntPtr.Zero);
        _dpi = hdcScreen != IntPtr.Zero ? (int)GetDeviceCaps(hdcScreen, 88 /*LOGPIXELSX*/) : 96;
        ReleaseDC(IntPtr.Zero, hdcScreen);
        if (_dpi <= 0) _dpi = 96;
        _scale = _dpi / 96f;

        int w = Scale(W), h = Scale(H);

        // 跟随"当前激活的显示器"居中：前台窗口 → 鼠标光标 → 主屏工作区（逐级兜底）
        var wa = GetTargetWorkArea();
        var workW = wa.right - wa.left;
        var workH = wa.bottom - wa.top;
        if (workW <= 0 || workH <= 0)
        {
            workW = GetSystemMetrics(80 /*SM_CXSCREEN*/);
            workH = GetSystemMetrics(81 /*SM_CYSCREEN*/);
            wa.left = wa.top = 0;
        }

        var hwnd = CreateWindowExW(
            WS_EX_APPWINDOW,
            ClassName, "HITAPEX",
            WS_POPUP,
            wa.left + (workW - w) / 2,
            wa.top + (workH - h) / 2,
            w, h, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
        {
            Program.WriteLog($"RunLoop: CreateWindowExW failed, err={Marshal.GetLastWin32Error()}");
            return FallbackMessageBox();
        }

        ShowWindow(hwnd, 5 /*SW_SHOW*/);
        UpdateWindow(hwnd);

        // 无头自检：AutoCloseMs>0 时窗口显示一段时间后自动关闭（用于自动化验证窗口能正常创建并跑消息循环）
        if (Program.AutoCloseMs > 0)
        {
            var delay = Program.AutoCloseMs;
            new Thread(() =>
            {
                Thread.Sleep(delay);
                PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }) { IsBackground = true }.Start();
        }

        try
        {
            // GetMessage 在 WM_QUIT 后返回 0（WM_DESTROY 时 PostQuitMessage）
            while (GetMessageW(out var msg, hwnd, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        finally
        {
            DestroyWindow(hwnd);
            UnregisterClassW(ClassName, wc.hInstance);
        }

        return _resultConfirmed;
    }

    /// <summary>自绘窗口无法创建时的降级方案：用系统 MessageBox 完成确认/提示，保证功能可用</summary>
    private static bool FallbackMessageBox()
    {
        Program.WriteLog($"FallbackMessageBox: mode={_mode}");
        if (_mode == Mode.Confirm)
        {
            var r = MessageBoxW(IntPtr.Zero, _line1 + "\n\n" + _line2,
                L("卸载 HITAPEX", "Uninstall HITAPEX"),
                MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2);
            _resultConfirmed = r == IDYES;
            return _resultConfirmed;
        }

        MessageBoxW(IntPtr.Zero, _line1, "HITAPEX",
            MB_OK | (_mode == Mode.ResultFail ? MB_ICONERROR : MB_ICONINFORMATION));
        return false;
    }

    /// <summary>
    /// 计算窗口应居中的目标显示器"工作区"：
    /// 1) 前台窗口所在显示器（用户正在操作的"当前激活显示器"）
    /// 2) 鼠标光标所在显示器
    /// 3) 主屏工作区（SystemParametersInfo SPI_GETWORKAREA）兜底
    /// </summary>
    private static RECT GetTargetWorkArea()
    {
        const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero
            && TryGetMonitorWork(MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST), out var work1))
            return work1;

        if (GetCursorPos(out var pt)
            && TryGetMonitorWork(MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST), out var work2))
            return work2;

        var primary = new RECT();
        SystemParametersInfoW(SPI_GETWORKAREA, 0, ref primary, 0);
        return primary;
    }

    private static bool TryGetMonitorWork(IntPtr hMonitor, out RECT work)
    {
        work = new RECT();
        if (hMonitor == IntPtr.Zero)
            return false;

        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfoW(hMonitor, ref mi))
            return false;

        if (mi.rcWork.right - mi.rcWork.left <= 0 || mi.rcWork.bottom - mi.rcWork.top <= 0)
            return false;

        work = mi.rcWork;
        return true;
    }

    // ═══════════════════════════════════════════════════════════════
    // 窗口过程
    // ═══════════════════════════════════════════════════════════════

    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_MOUSEMOVE:
            {
                var (x, y) = MousePos(lParam);
                var newCancel = Hit(BtnCancel, x, y);
                var newPrimary = Hit(IsSingleButton ? BtnSingle : BtnPrimary, x, y);
                var newClose = Hit(CloseHit, x, y);
                if (newCancel != _hoverCancel || newPrimary != _hoverPrimary || newClose != _hoverClose)
                {
                    _hoverCancel = newCancel;
                    _hoverPrimary = newPrimary;
                    _hoverClose = newClose;
                    InvalidateRect(hwnd, IntPtr.Zero, true);
                }
                return IntPtr.Zero;
            }

            case WM_LBUTTONDOWN:
            {
                var (x, y) = MousePos(lParam);

                // 整窗拖动（除按钮区外）：未命中任何按钮 → 交给系统按标题栏拖动。
                // 注意不能用 WM_NCHITTEST 返回 HTCAPTION：那会把客户区鼠标消息全部转走，
                // 导致按钮收不到 WM_LBUTTONDOWN/UP。
                var hitButton = Hit(CloseHit, x, y)
                                || Hit(BtnCancel, x, y)
                                || Hit(BtnPrimary, x, y)
                                || Hit(BtnSingle, x, y);
                if (!hitButton)
                {
                    ReleaseCapture();
                    SendMessageW(hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                    return IntPtr.Zero;
                }

                if ((IsSingleButton && Hit(BtnSingle, x, y)) || (!IsSingleButton && Hit(BtnPrimary, x, y)))
                {
                    _pressedPrimary = true;
                    InvalidateRect(hwnd, IntPtr.Zero, true);
                }
                return IntPtr.Zero;
            }

            case WM_LBUTTONUP:
            {
                var (x, y) = MousePos(lParam);
                var wasPressed = _pressedPrimary;
                _pressedPrimary = false;
                InvalidateRect(hwnd, IntPtr.Zero, true);

                if (IsSingleButton && Hit(BtnSingle, x, y))
                {
                    _resultConfirmed = false;
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;
                }

                if (Hit(BtnPrimary, x, y) && wasPressed && _mode == Mode.Confirm)
                {
                    _resultConfirmed = true;
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;
                }

                if (Hit(BtnCancel, x, y) || Hit(CloseHit, x, y))
                {
                    _resultConfirmed = false;
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;
                }
                return IntPtr.Zero;
            }

            case WM_KEYDOWN:
                if (wParam == (IntPtr)27 /*VK_ESCAPE*/)
                {
                    _resultConfirmed = false;
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
                return IntPtr.Zero;

            case WM_PAINT:
                BeginPaint(hwnd, out var ps);
                try
                {
                    Paint(ps.hdc);
                }
                finally
                {
                    EndPaint(hwnd, ref ps);
                }
                return IntPtr.Zero;

            case WM_ERASEBKGND:
                return new IntPtr(1);

            case WM_CLOSE:
                DestroyWindow(hwnd);
                return IntPtr.Zero;

            case WM_DESTROY:
                PostQuitMessage(0);
                return IntPtr.Zero;

            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 绘制
    // ═══════════════════════════════════════════════════════════════

    private static bool IsSingleButton => _mode != Mode.Confirm;

    private static void Paint(IntPtr hdc)
    {
        try
        {
            var rc = new RECT(0, 0, Scale(W), Scale(H));
            var mem = CreateCompatibleDC(hdc);
            var bmp = CreateCompatibleBitmap(hdc, rc.Right, rc.Bottom);
            var oldBmp = SelectObject(mem, bmp);
            try
            {
                // 背景
                FillRectColor(mem, ref rc, Color(0x0B0B0B));
                // 顶部品牌红条
                var banner = new RECT(0, 0, rc.Right, Scale(2));
                FillRectColor(mem, ref banner, Color(0xC60E0E));

                // 关闭按钮（右上角 X）
                DrawClose(mem, _hoverClose);

                // 图标
                DrawIcon(mem, rc);

                // 标题（结果页/信息页的提示；确认页的问题）
                DrawCentered(mem, _line1, 22f, Color(0xEEEEEE), FontStyle.Bold, Scale(112), true);
                if (!string.IsNullOrEmpty(_line2))
                    DrawCentered(mem, _line2, 13f, Color(0x9AA0AB), FontStyle.Regular, Scale(150), false);

                // 按钮
                if (IsSingleButton)
                    DrawButton(mem, BtnSingle, L("确 定", "OK"), true, _hoverPrimary, _pressedPrimary);
                else
                {
                    DrawButton(mem, BtnCancel, L("取消", "Cancel"), false, _hoverCancel, false);
                    DrawButton(mem, BtnPrimary, L("卸载", "Uninstall"), true, _hoverPrimary, _pressedPrimary);
                }

                BitBlt(hdc, 0, 0, rc.Right, rc.Bottom, mem, 0, 0, 0x00CC0020 /*SRCCOPY*/);
            }
            finally
            {
                SelectObject(mem, oldBmp);
                DeleteObject(bmp);
                DeleteDC(mem);
            }
        }
        catch (Exception ex)
        {
            Program.WriteLog($"Paint: {ex}");
        }
    }

    /// <summary>画红色六边形 + 白"H"（Confirm），或绿勾（结果成功），或红叹号（结果失败），或灰"!"（Info）</summary>
    private static void DrawIcon(IntPtr hdc, RECT rc)
    {
        int cx = rc.Right / 2, cy = Scale(58), r = Scale(26);

        var hex = new POINT[6];
        for (var i = 0; i < 6; i++)
        {
            var angle = Math.PI / 3.0 * i + Math.PI / 6.0;
            hex[i] = new POINT(x: cx + (int)(r * Math.Cos(angle)), y: cy + (int)(r * Math.Sin(angle)));
        }

        uint fill;
        uint stroke;
        string glyph;
        bool drawGlyph;

        switch (_mode)
        {
            case Mode.ResultOk:
            {
                DrawCheck(hdc, cx, cy, r, 0x1E5C2E, 0x7CF29C);
                return;
            }
            case Mode.ResultFail:
                fill = 0x7A1616; stroke = 0xFF9D9D; glyph = "!"; drawGlyph = true;
                break;
            case Mode.Info:
                fill = 0x3A3A3A; stroke = 0x9AA0AB; glyph = "!"; drawGlyph = true;
                break;
            default:
                fill = 0xC60E0E; stroke = 0xFFFFFF; glyph = "H"; drawGlyph = true;
                break;
        }

        var brush = CreateSolidBrush(fill);
        var pen = CreatePen(1, Math.Max(1, Scale(2)), stroke);
        var oldBrush = SelectObject(hdc, brush);
        var oldPen = SelectObject(hdc, pen);
        try
        {
            Polygon(hdc, hex, 6);

            if (!drawGlyph)
                return;

            var glyphFont = CreateFontW(-Scale(22), 0, 0, 0, 700,
                0, 0, 0, 1 /*DEFAULT_CHARSET*/, 0, 0, 0, 0, "Consolas");
            var oldFont = SelectObject(hdc, glyphFont);
            try
            {
                SetTextColor(hdc, Color(0xFFFFFF));
                SetBkMode(hdc, 1 /*TRANSPARENT*/);
                var gr = new RECT(cx - Scale(30), cy - Scale(20), cx + Scale(30), cy + Scale(20));
                DrawTextW(hdc, glyph, -1, ref gr, (uint)(0x0001 | 0x0024)); /*DT_CENTER|DT_VCENTER|DT_SINGLELINE*/
            }
            finally
            {
                SelectObject(hdc, oldFont);
                DeleteObject(glyphFont);
            }
        }
        finally
        {
            SelectObject(hdc, oldBrush);
            SelectObject(hdc, oldPen);
            DeleteObject(brush);
            DeleteObject(pen);
        }
    }

    private static bool DrawCheck(IntPtr hdc, int cx, int cy, int r, uint fill, uint stroke)
    {
        var brush = CreateSolidBrush(fill);
        var oldBrush = SelectObject(hdc, brush);
        try
        {
            if (!Ellipse(hdc, cx - r, cy - r, cx + r, cy + r)) return false;

            var pen = CreatePen(1, Math.Max(2, Scale(4)), stroke);
            var oldPen = SelectObject(hdc, pen);
            try
            {
                MoveToEx(hdc, cx - r / 2, cy, IntPtr.Zero);
                LineTo(hdc, cx - r / 6, cy + r / 2);
                LineTo(hdc, cx + r / 2, cy - r / 3);
            }
            finally
            {
                SelectObject(hdc, oldPen);
                DeleteObject(pen);
            }
            return true;
        }
        finally
        {
            SelectObject(hdc, oldBrush);
            DeleteObject(brush);
        }
    }

    private static void DrawClose(IntPtr hdc, bool hover)
    {
        var x0 = Scale(CloseHit.left);
        var y0 = Scale(CloseHit.top);
        var size = Scale(16);
        var x1 = x0 + size;
        var y1 = y0 + size;

        if (hover)
        {
            var rc = new RECT(x0, y0, x1, y1);
            FillRectColor(hdc, ref rc, 0xE81123);
        }

        var pen = CreatePen(1, Scale(2), hover ? Color(0xFFFFFF) : Color(0x9AA0AB));
        var oldPen = SelectObject(hdc, pen);
        try
        {
            MoveToEx(hdc, x0 + Scale(3), y0 + Scale(3), IntPtr.Zero);
            LineTo(hdc, x1 - Scale(3), y1 - Scale(3));
            MoveToEx(hdc, x1 - Scale(3), y0 + Scale(3), IntPtr.Zero);
            LineTo(hdc, x0 + Scale(3), y1 - Scale(3));
        }
        finally
        {
            SelectObject(hdc, oldPen);
            DeleteObject(pen);
        }
    }

    private static void DrawButton(IntPtr hdc, RECT layout, string text, bool primary, bool hover, bool pressed)
    {
        var rc = new RECT(Scale(layout.left), Scale(layout.top), Scale(layout.right), Scale(layout.bottom));

        uint bg, fg;
        if (primary)
        {
            bg = pressed ? (uint)0x600707 : (uint)(hover ? 0xD51616 : 0xC60E0E);
            fg = (uint)0xFFFFFF;
        }
        else
        {
            bg = (uint)(hover ? 0x4A4A4A : 0x3A3A3A);
            fg = (uint)0xEEEEEE;
        }
        var border = bg;

        var brush = CreateSolidBrush(bg);
        var pen = CreatePen(1, 1, border);
        var oldBrush = SelectObject(hdc, brush);
        var oldPen = SelectObject(hdc, pen);
        try
        {
            RoundRect(hdc, rc.left, rc.top, rc.right, rc.bottom, Scale(8), Scale(8));
            var font = CreateFontW(-Scale(14), 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 0, 0, "Microsoft YaHei");
            var oldFont = SelectObject(hdc, font);
            try
            {
                SetTextColor(hdc, fg);
                SetBkMode(hdc, 1);
                var gr = new RECT(rc.left, rc.top, rc.right, rc.bottom);
                DrawTextW(hdc, text, -1, ref gr, 0x0001 | 0x0024 | 0x0020 /*DT_CENTER|DT_VCENTER|DT_SINGLELINE*/);
            }
            finally
            {
                SelectObject(hdc, oldFont);
                DeleteObject(font);
            }
        }
        finally
        {
            SelectObject(hdc, oldBrush);
            SelectObject(hdc, oldPen);
            DeleteObject(brush);
            DeleteObject(pen);
        }
    }

    private static void DrawCentered(IntPtr hdc, string text, float ptSize, uint color, FontStyle style, int y, bool wordWrap)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var font = CreateFontW(-Scale((int)(ptSize * 96f / 72f)), 0, 0, 0,
            style == FontStyle.Bold ? 700 : 400, 0, 0, 0, 1, 0, 0, 0, 0, "Microsoft YaHei");
        var oldFont = SelectObject(hdc, font);
        try
        {
            SetTextColor(hdc, color);
            SetBkMode(hdc, 1);
            var gr = new RECT(Scale(24), y, Scale(W) - Scale(24), y + Scale(64));
            uint fmt = 0x0001 /*DT_CENTER*/;
            fmt |= (uint)(wordWrap ? 0x0010 /*DT_WORDBREAK*/ : 0x0020 /*DT_SINGLELINE*/);
            fmt |= (uint)(0x0008 /*DT_VCENTER*/ | 0x0100 /*DT_NOCLIP*/);
            DrawTextW(hdc, text, -1, ref gr, fmt);
        }
        finally
        {
            SelectObject(hdc, oldFont);
            DeleteObject(font);
        }
    }

    /// <summary>用指定颜色填充矩形（创建/删除画刷封装）</summary>
    private static void FillRectColor(IntPtr hdc, ref RECT r, uint color)
    {
        var brush = CreateSolidBrush(color);
        if (brush != IntPtr.Zero)
        {
            FillRect(hdc, ref r, brush);
            DeleteObject(brush);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 工具
    // ═══════════════════════════════════════════════════════════════

    private enum FontStyle { Regular, Bold }

    private static int Scale(int v) => (int)MathF.Round(v * _scale);

    private static (int, int) MousePos(IntPtr lParam) =>
        (lParam.ToInt32() & 0xFFFF, (lParam.ToInt32() >> 16) & 0xFFFF);

    private static bool Hit(RECT layout, int x, int y)
    {
        int l = Scale(layout.left), t = Scale(layout.top), r = Scale(layout.right), b = Scale(layout.bottom);
        return x >= l && x <= r && y >= t && y <= b;
    }

    private static uint Color(byte rgb) =>
        (uint)((0xFF << 24) | (rgb << 16) | (rgb << 8) | rgb);
    private static uint Color(int rgb) =>
        (uint)(0xFF000000 | (rgb & 0xFFFFFF));
    private static uint Color(uint rgb) =>
        0xFF000000 | (rgb & 0xFFFFFF);

    private static string L(string zh, string en) =>
        System.Globalization.CultureInfo.CurrentUICulture.Name
            .StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? zh : en;

    // ═══════════════════════════════════════════════════════════════
    // Win32 P/Invoke
    // ═══════════════════════════════════════════════════════════════

    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_PAINT = 0x000F;
    private const uint WM_ERASEBKGND = 0x0014;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_DESTROY = 0x0002;
    private const uint WM_NCLBUTTONDOWN = 0x00A1;
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_APPWINDOW = 0x00040000;
    private const uint SPI_GETWORKAREA = 0x0030;
    private const int HTCAPTION = 2;

    // MessageBox（自绘失败时的降级用）
    private const uint MB_OK = 0x0000;
    private const uint MB_YESNO = 0x0004;
    private const uint MB_ICONQUESTION = 0x0020;
    private const uint MB_ICONINFORMATION = 0x0040;
    private const uint MB_ICONERROR = 0x0010;
    private const uint MB_DEFBUTTON2 = 0x0100;
    private const int IDYES = 6;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

    [DllImport("user32.dll")]
    private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left, top, right, bottom;
        public RECT(int l, int t, int r, int b) { left = l; top = t; right = r; bottom = b; }

        public int Right => right;
        public int Bottom => bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public int cbSize;
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        public IntPtr hIconSm;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore;
        public int fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string lpClassName, IntPtr hInstance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint dwExStyle, string lpClassName, string lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent,
        IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool UpdateWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int cx, int cy);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int w, int h, IntPtr hdcSrc, int x1, int y1, uint rop);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreatePen(int fnStyle, int nWidth, uint color);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int FillRect(IntPtr hdc, ref RECT lprc, IntPtr hbr);

    [DllImport("gdi32.dll")]
    private static extern bool RoundRect(IntPtr hdc, int left, int top, int right, int bottom, int w, int h);

    [DllImport("gdi32.dll")]
    private static extern bool Ellipse(IntPtr hdc, int l, int t, int r, int b);

    [DllImport("gdi32.dll")]
    private static extern bool Polygon(IntPtr hdc, POINT[] points, int count);

    [DllImport("gdi32.dll")]
    private static extern bool MoveToEx(IntPtr hdc, int x, int y, IntPtr lpPoint);

    [DllImport("gdi32.dll")]
    private static extern bool LineTo(IntPtr hdc, int x, int y);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int cHeight, int cWidth, int cEscapement, int cOrientation,
        int cWeight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision,
        uint clipPrecision, uint quality, uint pitchAndFamily, string faceName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(IntPtr hdc, string text, int cch, ref RECT rect, uint format);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(IntPtr hdc, uint color);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(IntPtr hdc, int mode);
}