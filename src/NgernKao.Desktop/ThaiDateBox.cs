namespace NgernKao;

// A date in พ.ศ. (20/12/2569): typed (20122569, 20122026, 20/12/2569 …, see
// ThaiDates.Parse) or picked on a small calendar. Value is the date itself.
public sealed class ThaiDateBox : UserControl
{
    readonly TextBox text;
    readonly Button pick;
    DateTime date;

    public event EventHandler? ValueChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DateTime Value
    {
        get => date;
        set
        {
            var v = value.Date;
            text.Text = ThaiDates.Show(v);
            text.BackColor = SystemColors.Window;
            if (v == date) return;
            date = v;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ThaiDateBox(DateTime start)
    {
        date = start.Date;
        text = new TextBox { Text = ThaiDates.Show(date), Width = Ui.S(110), MaxLength = 10, PlaceholderText = "วว/ดด/ปปปป", Location = new Point(0, 0) };
        pick = new Button { Text = "▾", Width = Ui.S(30), Height = text.Height, Location = new Point(text.Width + Ui.S(2), 0), TabStop = false };
        Size = new Size(pick.Right, text.Height);
        Controls.AddRange([text, pick]);
        text.Leave += (_, _) => Take();
        text.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Take(); e.SuppressKeyPress = true; } };
        pick.Click += (_, _) => ShowCalendar();
    }

    void Take()
    {
        if (ThaiDates.Parse(text.Text) is DateTime d) Value = d;
        else text.BackColor = Color.FromArgb(254, 226, 226);
    }

    void ShowCalendar()
    {
        var pop = new Form
        {
            FormBorderStyle = FormBorderStyle.FixedToolWindow, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Text = "เลือกวันที่", Font = Font, ClientSize = new Size(Ui.S(7 * 36 + 16), Ui.S(8 * 30 + 16)), TopMost = true,
        };
        var at = PointToScreen(new Point(0, Height));
        pop.Location = at;
        int y = date.Year, m = date.Month;
        void Draw()
        {
            pop.SuspendLayout();
            pop.Controls.Clear();
            var prev = new Button { Text = "‹", Bounds = new Rectangle(Ui.S(8), Ui.S(6), Ui.S(36), Ui.S(26)) };
            var next = new Button { Text = "›", Bounds = new Rectangle(pop.ClientSize.Width - Ui.S(44), Ui.S(6), Ui.S(36), Ui.S(26)) };
            var title = new Label { Text = ThaiDates.Months[m - 1] + " " + (y + ThaiDates.Offset), TextAlign = ContentAlignment.MiddleCenter, Font = new Font(Font, FontStyle.Bold),
                                    Bounds = new Rectangle(Ui.S(48), Ui.S(6), pop.ClientSize.Width - Ui.S(96), Ui.S(26)) };
            prev.Click += (_, _) => { if (--m < 1) { m = 12; y--; } Draw(); };
            next.Click += (_, _) => { if (++m > 12) { m = 1; y++; } Draw(); };
            pop.Controls.AddRange([prev, title, next]);
            string[] days = ["อา", "จ", "อ", "พ", "พฤ", "ศ", "ส"];
            for (int i = 0; i < 7; i++)
                pop.Controls.Add(new Label { Text = days[i], ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(Ui.S(8 + i * 36), Ui.S(36), Ui.S(36), Ui.S(22)) });
            int first = (int)new DateTime(y, m, 1).DayOfWeek;
            for (int d = 1; d <= DateTime.DaysInMonth(y, m); d++)
            {
                int cell = first + d - 1;
                var day = new DateTime(y, m, d);
                var b = new Button
                {
                    Text = d.ToString(), FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(Ui.S(8 + cell % 7 * 36), Ui.S(60 + cell / 7 * 30), Ui.S(34), Ui.S(28)),
                    BackColor = day == date ? Color.FromArgb(21, 94, 117) : SystemColors.Window, ForeColor = day == date ? Color.White : SystemColors.ControlText,
                };
                b.FlatAppearance.BorderColor = day == DateTime.Today ? Color.FromArgb(21, 94, 117) : SystemColors.Window;
                b.Click += (_, _) => { pop.Close(); Value = day; };
                pop.Controls.Add(b);
            }
            pop.ResumeLayout();
        }
        Draw();
        pop.Deactivate += (_, _) => pop.Close();
        pop.FormClosed += (_, _) => pop.Dispose();
        pop.Show(FindForm());
    }
}
