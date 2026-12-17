using System.Text;
using System.Text.RegularExpressions;

namespace NgernKao;

// Reads the total due from an Express Accounting screen (an MFC program):
// a sale (ขายเงินสด, and ขายเงินเชื่อ) or a billing note (ใบวางบิล). Each form
// is a dialog of plain Win32 controls, so the text of each box is read with
// WM_GETTEXT: no OCR, any screen size or Windows scale.
// Control IDs (see README.md, check them with --probe on a new Express version):
//   both   426 Static "จำนวนเงินรวมทั้งสิ้น" (label of the total)
//          502 Edit   document number
//   sale   540 Edit   the total due          531 Edit  sum of the rows (0 = no items)
//   credit sales are the same form with a VAT rate box at 540:
//          542 Edit   the total due          533 Edit  sum of the rows
//          2504 Button (hidden) disabled while the bill is being edited, enabled after ESC
//          8   Edit   the grid's in-cell editor, visible only while a row is being typed
//   bill   512 Edit   the total due          505 Edit customer code, 506 Static name
//          toolbar 59392: Save (53507) enabled and Edit (53505) pressed while editing
// The controls are ANSI (Thai code page 874): read through the Unicode call,
// Windows cuts the text short, so it is read as ANSI and decoded here.
public sealed record ExpressRead(bool Ok, string Message, decimal Amount = 0, string Raw = "",
    string Kind = "", string DocNo = "", string Customer = "")
{
    // The Express main window the bill was found in (zero = none): this
    // program's windows open on the same screen.
    public IntPtr Window { get; init; }
    // For the log: which check failed, in plain words.
    public string Detail { get; init; } = "";
    // The Express screen's own name for a sale ("ขายเงินสด", "ขายเงินเชื่อ").
    public string Screen { get; init; } = "";

    // What the confirm window shows above the amount.
    public string Describe => Kind == "bill"
        ? "ใบวางบิล " + DocNo + (Customer != "" ? "\n" + Customer : "")
        : "บิล" + (Screen != "" ? Screen : "ขายเงินสด") + (DocNo != "" ? " " + DocNo : "") + " · จำนวนเงินรวมทั้งสิ้น";

    // The bill number shown with the QR. A PromptPay QR cannot carry it to
    // the bank: it is for the cashier and the customer to see only.
    public string Note => DocNo == "" ? "" : (Kind == "bill" ? "ใบวางบิล " : "") + DocNo;
}

public static partial class ExpressReader
{
    const int IdCreditTotal = 542, IdCreditSubtotal = 533;
    const int IdTotal = 540, IdTotalLabel = 426, IdSubtotal = 531, IdNotEditing = 2504, IdCellEditor = 8, IdDocNo = 502;
    const int IdBillTotal = 512, IdBillCustomer = 505, IdBillCustomerName = 506;
    const int IdToolbar = 59392, CmdSave = 53507, CmdEdit = 53505;
    static readonly string[] ProcessNames = ["ExpressI", "Express"];

    // A document code: letters, digits, - and /.
    [GeneratedRegex(@"^[A-Za-z0-9/-]{1,20}$")]
    private static partial Regex CodeText();

    public static ExpressRead Read()
    {
        var first = ReadOnce();
        if (!first.Ok) return first;
        // Read again a moment later: the total must not be changing.
        Thread.Sleep(200);
        var second = ReadOnce();
        if (!second.Ok) return second;
        if (second.Amount != first.Amount || second.DocNo != first.DocNo || second.Kind != first.Kind)
            return new ExpressRead(false, "ยอดใน Express กำลังเปลี่ยน รอให้ยอดนิ่งแล้วกดใหม่");
        return second;
    }

    static ExpressRead ReadOnce()
    {
        var form = FindForm(out var scope, out var kind, out var top);
        if (form == IntPtr.Zero)
            return new ExpressRead(false, "ไม่พบหน้าขายเงินสด ขายเงินเชื่อ หรือใบวางบิลของ Express\nเปิดเอกสารที่ต้องการรับเงินให้อยู่ด้านหน้าก่อน");
        // The cashier must see the bill to check it against the QR.
        if (Native.IsIconic(top) || Native.IsIconic(scope))
            return new ExpressRead(false, "Express ถูกย่ออยู่ กรุณาเปิดหน้าต่างโปรแกรมเพื่อตรวจสอบยอดกับ QR ด้วย") { Window = top };
        RefreshUi(top);
        return (kind == "bill" ? ReadBill(form, scope) : ReadSale(form, scope)) with { Window = top, Screen = ScreenName(scope) };
    }

    static ExpressRead ReadSale(IntPtr form, IntPtr scope)
    {
        var notEditing = FindChild(scope, IdNotEditing, "Button", visibleOnly: false);
        if (notEditing == IntPtr.Zero)
            return new ExpressRead(false, "อ่านสถานะบิลใน Express ไม่ได้ (Express รุ่นนี้อาจไม่รองรับ)") { Detail = "no control 2504" };
        if (!Native.IsWindowEnabled(notEditing) || FindChild(form, IdCellEditor, "Edit", visibleOnly: true) != IntPtr.Zero)
            return new ExpressRead(false, "บิลยังแก้ไขอยู่\nกด ESC ออกจากการแก้ไขใน Express ก่อน แล้วกดใหม่");

        // A credit sale keeps its total two boxes on (540 is its VAT rate there).
        bool credit = FindChild(form, IdCreditTotal, "Edit", visibleOnly: true) != IntPtr.Zero;
        var raw = Text(FindChild(form, credit ? IdCreditTotal : IdTotal, "Edit", visibleOnly: true)).Trim();
        var sub = Text(FindChild(form, credit ? IdCreditSubtotal : IdSubtotal, "Edit", visibleOnly: true)).Trim();
        if (!Money.TryParse(raw, out var amount))
            return new ExpressRead(false, $"อ่านยอดรวมไม่ได้ (\"{raw}\") — ไม่สร้าง QR", 0, raw);
        if (!Money.TryParse(sub, out var subtotal) || subtotal <= 0 || amount <= 0)
            return new ExpressRead(false, "บิลนี้ยังไม่มีรายการ หรือยอดเป็น 0 — ไม่สร้าง QR", 0, raw);
        return new ExpressRead(true, "", amount, raw, "sale", Code(FindChild(form, IdDocNo, "Edit", visibleOnly: true)));
    }

    static ExpressRead ReadBill(IntPtr form, IntPtr scope)
    {
        // Editing: the Save button is enabled (and Edit pressed). A dialog of
        // Express in front (e.g. เลือกเอกสารที่จะวางบิล) also means not done.
        var tb = FindChild(scope, IdToolbar, "ToolbarWindow32", visibleOnly: true);
        if (tb == IntPtr.Zero || ToolbarState(tb, CmdSave) < 0 || ToolbarState(tb, CmdEdit) < 0)
            return new ExpressRead(false, "อ่านสถานะใบวางบิลใน Express ไม่ได้ (Express รุ่นนี้อาจไม่รองรับ)") { Detail = "toolbar not found" };
        int save = ToolbarState(tb, CmdSave), edit = ToolbarState(tb, CmdEdit);
        var dialogs = ExpressWindows().FindAll(h => ClassOf(h) == "#32770");
        if ((save & Native.TBSTATE_ENABLED) != 0 || (edit & Native.TBSTATE_CHECKED) != 0 || dialogs.Count > 0)
            return new ExpressRead(false, "ใบวางบิลยังแก้ไขอยู่\nบันทึก หรือกด ESC ออกจากการแก้ไขใน Express ก่อน แล้วกดใหม่")
            {
                Detail = $"toolbar save={save} edit={edit} dialogs={string.Join(", ", dialogs.Select(d => "\"" + Text(d).Trim() + "\""))}",
            };

        var raw = Text(FindChild(form, IdBillTotal, "Edit", visibleOnly: true)).Trim();
        if (!Money.TryParse(raw, out var amount))
            return new ExpressRead(false, $"อ่านยอดรวมไม่ได้ (\"{raw}\") — ไม่สร้าง QR", 0, raw);
        if (amount <= 0)
            return new ExpressRead(false, "ใบวางบิลนี้ยังไม่มีรายการ หรือยอดเป็น 0 — ไม่สร้าง QR", 0, raw);
        var doc = Code(FindChild(form, IdDocNo, "Edit", visibleOnly: true));
        if (doc == "")
            return new ExpressRead(false, "อ่านเลขที่ใบวางบิลไม่ได้ — ไม่สร้าง QR", 0, raw);
        // Customer codes may hold Thai digits: shown only, so any word will do.
        var cust = Text(FindChild(form, IdBillCustomer, "Edit", visibleOnly: true)).Trim();
        if (cust.Length > 20 || cust.Contains(' ')) cust = "";
        var name = Text(FindChild(form, IdBillCustomerName, "Static", visibleOnly: true)).Replace('•', ' ').Trim();
        name = string.Join(" ", name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return new ExpressRead(true, "", amount, raw, "bill", doc, (cust + " " + name).Trim());
    }

    static string Code(IntPtr h)
    {
        var t = Text(h).Trim();
        return CodeText().IsMatch(t) ? t : "";
    }

    // TB_GETSTATE of a toolbar command; -1 when the toolbar has no such button.
    static int ToolbarState(IntPtr tb, int cmd)
    {
        if (Native.SendMessageTimeout(tb, Native.TB_COMMANDTOINDEX, (IntPtr)cmd, IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 1000, out var ix) == IntPtr.Zero || unchecked((int)ix.ToInt64()) < 0)
            return -1;
        if (Native.SendMessageTimeout(tb, Native.TB_GETSTATE, (IntPtr)cmd, IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 1000, out var st) == IntPtr.Zero)
            return -1;
        return unchecked((int)st.ToInt64());
    }

    // What MFC does when Express goes idle: every window updates its toolbar
    // buttons and controls. Express skips it until it handles some input, so
    // right after saving the toolbar could still say "editing". Asked for here
    // before reading.
    static void RefreshUi(IntPtr top)
    {
        const uint WM_IDLEUPDATECMDUI = 0x0363;
        var all = new List<IntPtr> { top };
        Native.EnumChildWindows(top, (h, _) => { all.Add(h); return true; }, IntPtr.Zero);
        foreach (var h in all)
            Native.SendMessageTimeout(h, WM_IDLEUPDATECMDUI, (IntPtr)1, IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 200, out _);
    }

    // The Express form in front: a sale (total box 540) or a billing note
    // (total box 512 in a window titled …ใบวางบิล), each with the label
    // "จำนวนเงินรวมทั้งสิ้น". With several open, the active MDI child wins.
    // scope is that child (or the main window), where the edit state lives.
    static IntPtr FindForm(out IntPtr scope, out string kind, out IntPtr top)
    {
        top = IntPtr.Zero;
        scope = IntPtr.Zero;
        kind = "";
        var fg = Native.GetForegroundWindow();
        var tops = ExpressWindows().FindAll(h => ClassOf(h) != "#32770");
        tops.Sort((a, b) => (b == fg ? 1 : 0) - (a == fg ? 1 : 0)); // the Express window in front first
        foreach (var t in tops)
        {
            top = t;
            var mdi = FindByClass(top, "MDIClient");
            var active = mdi != IntPtr.Zero ? Native.SendMessage(mdi, Native.WM_MDIGETACTIVE, IntPtr.Zero, IntPtr.Zero) : IntPtr.Zero;
            var root = active != IntPtr.Zero ? active : top;
            var total = FindChild(root, IdTotal, "Edit", visibleOnly: true);
            kind = "sale";
            if (total == IntPtr.Zero && Text(root).Contains("ใบวางบิล"))
            {
                total = FindChild(root, IdBillTotal, "Edit", visibleOnly: true);
                kind = "bill";
            }
            if (total == IntPtr.Zero) continue;
            var form = Native.GetParent(total);
            var label = FindChild(form, IdTotalLabel, "Static", visibleOnly: true);
            if (label == IntPtr.Zero || !Text(label).Contains("รวมทั้งสิ้น")) continue;
            scope = root;
            return form;
        }
        kind = "";
        top = IntPtr.Zero;
        return IntPtr.Zero;
    }

    // For --probe: what this program sees of every Express window, so a
    // screen that will not read can be explained from one file.
    public static string Diagnose()
    {
        var sb = new StringBuilder();
        string W(IntPtr h)
        {
            Native.GetWindowRect(h, out var r);
            return $"0x{h.ToInt64():X} class={ClassOf(h)} id={Native.GetDlgCtrlID(h)} visible={Native.IsWindowVisible(h)} enabled={Native.IsWindowEnabled(h)} " +
                   $"min={Native.IsIconic(h)} rect={r.Left},{r.Top},{r.Right - r.Left}x{r.Bottom - r.Top} text=\"{Text(h).Replace("\r", " ").Replace("\n", " ")}\"";
        }
        sb.Append($"foreground: {W(Native.GetForegroundWindow())}\n");
        var procs = ProcessNames.SelectMany(n => System.Diagnostics.Process.GetProcessesByName(n)).ToList();
        sb.Append("express processes: " + string.Join(", ", procs.Select(p => p.ProcessName + "#" + p.Id)) + (procs.Count == 0 ? "none" : "") + "\n");
        procs.ForEach(p => p.Dispose());
        foreach (var top in ExpressWindows())
        {
            sb.Append($"\ntop: {W(top)}\n");
            var mdi = FindByClass(top, "MDIClient");
            var active = mdi != IntPtr.Zero ? Native.SendMessage(mdi, Native.WM_MDIGETACTIVE, IntPtr.Zero, IntPtr.Zero) : IntPtr.Zero;
            sb.Append($"  active child: {(active != IntPtr.Zero ? W(active) : "none")}\n");
            foreach (var (name, id, cls) in new[] { ("total sale", IdTotal, "Edit"), ("total credit", IdCreditTotal, "Edit"), ("total bill", IdBillTotal, "Edit"), ("label", IdTotalLabel, "Static"),
                                                     ("docno", IdDocNo, "Edit"), ("subtotal", IdSubtotal, "Edit"), ("not editing", IdNotEditing, "Button"), ("cell editor", IdCellEditor, "Edit"), ("toolbar", IdToolbar, "ToolbarWindow32") })
            {
                var all = new List<IntPtr>();
                Native.EnumChildWindows(top, (h, _) => { if (Native.GetDlgCtrlID(h) == id && ClassOf(h) == cls) all.Add(h); return true; }, IntPtr.Zero);
                foreach (var h in all)
                {
                    sb.Append($"  {name}: {W(h)}\n");
                    if (cls == "ToolbarWindow32") sb.Append($"    save={ToolbarState(h, CmdSave)} edit={ToolbarState(h, CmdEdit)}\n");
                }
                if (all.Count == 0) sb.Append($"  {name}: none\n");
            }
        }
        var form = FindForm(out var scope, out var kind, out _);
        sb.Append($"\nFindForm: form=0x{form.ToInt64():X} scope=0x{scope.ToInt64():X} kind={kind}\n");
        // Every visible box of that form, to find where a new version keeps its numbers.
        if (form != IntPtr.Zero)
            Native.EnumChildWindows(form, (h, _) =>
            {
                if (Native.IsWindowVisible(h) && ClassOf(h) is "Edit" or "Static" or "Button") sb.Append($"  control: {W(h)}\n");
                return true;
            }, IntPtr.Zero);
        return sb.ToString();
    }

    // "IV - 0.IV.ขายเงินเชื่อ ลูกค้า" -> "ขายเงินเชื่อ"; "" when not of that form.
    static string ScreenName(IntPtr window)
    {
        var t = Text(window);
        var dot = t.LastIndexOf('.');
        if (dot < 0) return "";
        var name = Regex.Split(t[(dot + 1)..].Trim(), @"[\s\u00A0]+")[0];
        return name.StartsWith("ขาย") ? name : "";
    }

    static List<IntPtr> ExpressWindows()
    {
        var pids = new HashSet<uint>();
        foreach (var n in ProcessNames)
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(n))
            {
                pids.Add((uint)p.Id);
                p.Dispose();
            }
        var list = new List<IntPtr>();
        if (pids.Count == 0) return list;
        Native.EnumWindows((h, _) =>
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pids.Contains(pid) && Native.IsWindowVisible(h)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static IntPtr FindChild(IntPtr parent, int id, string cls, bool visibleOnly)
    {
        var found = IntPtr.Zero;
        if (parent == IntPtr.Zero) return found;
        Native.EnumChildWindows(parent, (h, _) =>
        {
            if (Native.GetDlgCtrlID(h) == id && ClassOf(h) == cls && (!visibleOnly || Native.IsWindowVisible(h)))
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static IntPtr FindByClass(IntPtr parent, string cls)
    {
        var found = IntPtr.Zero;
        Native.EnumChildWindows(parent, (h, _) =>
        {
            if (ClassOf(h) == cls) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static string ClassOf(IntPtr h)
    {
        var sb = new StringBuilder(64);
        Native.GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    static readonly Encoding Thai = MakeThai();
    static Encoding MakeThai()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(874);
    }

    // WM_GETTEXT with a time limit, so a busy Express cannot freeze this
    // program. Express's boxes are ANSI: ask for ANSI text and decode it as Thai.
    static string Text(IntPtr h)
    {
        if (h == IntPtr.Zero) return "";
        var buf = new byte[512];
        var ok = Native.SendMessageTimeoutA(h, Native.WM_GETTEXT, (IntPtr)buf.Length, buf, Native.SMTO_ABORTIFHUNG, 1000, out var n);
        if (ok == IntPtr.Zero) return "";
        int len = Math.Clamp(unchecked((int)n.ToInt64()), 0, buf.Length);
        return Thai.GetString(buf, 0, len);
    }
}
