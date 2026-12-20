using System.Drawing;
using System.Drawing.Printing;

namespace RomeoPrint;

/// <summary>Admin screen: create profiles and capture each one's driver settings once.</summary>
public sealed class ProfileManagerForm : Form
{
    readonly ProfileFile _file;
    readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false, Font = new Font("Segoe UI", 11f) };
    readonly TextBox _name = new() { Width = 420 };
    readonly TextBox _group = new() { Width = 420 };
    readonly ComboBox _printer = new() { Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Button _driver = new() { Text = "פתיחת הגדרות הדרייבר של המדפסת…", Width = 420, Height = 44, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
    readonly Label _summary = new() { Width = 420, Height = 60, ForeColor = Color.DarkGreen };
    readonly ComboBox _fit = new() { Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox _rotate = new() { Text = "סיבוב אוטומטי של הקובץ לכיוון הנייר", AutoSize = true };
    readonly CheckBox _mirror = new() { Text = "היפוך מראה ע\"י התוכנה (רק אם לא מסמנים Mirror בדרייבר)", AutoSize = true };
    readonly NumericUpDown _copies = new() { Minimum = 1, Maximum = 999, Width = 80 };
    readonly TextBox _color = new() { Width = 120 };
    readonly TextBox _notes = new() { Width = 420, Height = 210, Multiline = true, ScrollBars = ScrollBars.Vertical };
    bool _loading;

    PrintProfile? Current => _list.SelectedIndex >= 0 ? _file.Profiles[_list.SelectedIndex] : null;

    public ProfileManagerForm(ProfileFile file)
    {
        _file = file;
        Text = "ניהול פרופילים";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        Font = new Font("Segoe UI", 10.5f);
        Size = new Size(1100, 820);
        MinimumSize = new Size(950, 700);
        StartPosition = FormStartPosition.CenterParent;

        foreach (string p in PrinterSettings.InstalledPrinters) _printer.Items.Add(p);
        _fit.Items.AddRange(new object[] { "מתיחה לגודל הנייר המדויק (מומלץ לקנבה)", "התאמה בתוך הנייר (שומר יחס, ייתכנו פסים לבנים)", "מילוי הנייר (שומר יחס, ייתכן חיתוך)", "גודל אמיתי של הקובץ, ממורכז (לסובלימציה מ-PDF)" });

        // Left list (appears on the right in RTL)
        var left = new Panel { Dock = DockStyle.Left, Width = 330, Padding = new Padding(8) };
        var listButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 120, FlowDirection = FlowDirection.RightToLeft };
        Button B(string t, EventHandler h) { var b = new Button { Text = t, Width = 100, Height = 34 }; b.Click += h; return b; }
        listButtons.Controls.AddRange(new Control[]
        {
            B("חדש", (_, _) => AddProfile(new PrintProfile { Name = "פרופיל חדש" })),
            B("שכפול", (_, _) => { if (Current is { } c) AddProfile(Clone(c)); }),
            B("מחיקה", (_, _) => DeleteCurrent()),
            B("למעלה ▲", (_, _) => MoveProfile(-1)),
            B("למטה ▼", (_, _) => MoveProfile(1)),
            B("ייצוא…", (_, _) => Export()),
            B("ייבוא…", (_, _) => Import()),
        });
        left.Controls.Add(_list);
        left.Controls.Add(new Label { Dock = DockStyle.Top, Height = 30, Text = "פרופילים", Font = new Font("Segoe UI", 12f, FontStyle.Bold) });
        left.Controls.Add(listButtons);

        // Editor
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), AutoScroll = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
            grid.Controls.Add(c);
        }
        Row("שם הכפתור:", _name);
        Row("קבוצה:", _group);
        Row("מדפסת:", _printer);
        Row("הגדרות דרייבר:", _driver);
        Row("", _summary);
        Row("התאמה לנייר:", _fit);
        Row("", _rotate);
        Row("", _mirror);
        Row("כמות ברירת מחדל:", _copies);
        Row("צבע כפתור (#hex):", _color);
        Row("מה לבחור בדרייבר\n(ההגדרות מהמק):", _notes);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8) };
        var close = new Button { Text = "שמירה וסגירה", Width = 160, Height = 38, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
        close.Click += (_, _) => { ProfileStore.Save(_file); Close(); };
        var reset = new Button { Text = "טעינת פרופילי ברירת המחדל מהמק", Width = 270, Height = 38 };
        reset.Click += (_, _) => AddMissingDefaults();
        bottom.Controls.AddRange(new Control[] { close, reset });

        Controls.Add(grid);
        Controls.Add(left);
        Controls.Add(bottom);

        _list.SelectedIndexChanged += (_, _) => LoadCurrent();
        _driver.Click += (_, _) => EditDriver();
        foreach (var c in new Control[] { _name, _group, _color, _notes }) c.TextChanged += (_, _) => StoreCurrent();
        _printer.SelectedIndexChanged += (_, _) => { if (!_loading && Current is { } p && p.PrinterName != (string?)_printer.SelectedItem) { p.DevMode = null; StoreCurrent(); LoadCurrent(); } };
        _fit.SelectedIndexChanged += (_, _) => StoreCurrent();
        _rotate.CheckedChanged += (_, _) => StoreCurrent();
        _mirror.CheckedChanged += (_, _) => StoreCurrent();
        _copies.ValueChanged += (_, _) => StoreCurrent();
        FormClosing += (_, _) => ProfileStore.Save(_file);

        RefreshList(0);
    }

    void RefreshList(int select)
    {
        _list.Items.Clear();
        foreach (var p in _file.Profiles) _list.Items.Add((p.IsReady ? "✔ " : "✖ ") + (string.IsNullOrEmpty(p.Group) ? "" : p.Group + " · ") + p.Name);
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Clamp(select, 0, _list.Items.Count - 1); else LoadCurrent();
    }

    void LoadCurrent()
    {
        _loading = true;
        var p = Current;
        foreach (Control c in new Control[] { _name, _group, _printer, _driver, _fit, _rotate, _mirror, _copies, _color, _notes }) c.Enabled = p != null;
        if (p != null)
        {
            _name.Text = p.Name;
            _group.Text = p.Group;
            _printer.SelectedItem = _printer.Items.Contains(p.PrinterName) ? p.PrinterName : null;
            _fit.SelectedIndex = (int)p.Fit;
            _rotate.Checked = p.AutoRotate;
            _mirror.Checked = p.MirrorInApp;
            _copies.Value = Math.Clamp(p.DefaultCopies, 1, 999);
            _color.Text = p.Color;
            _notes.Text = p.Notes;
            _summary.Text = string.IsNullOrEmpty(p.PrinterName) ? "בחרו מדפסת" :
                !_printer.Items.Contains(p.PrinterName) ? $"המדפסת \"{p.PrinterName}\" לא מותקנת במחשב הזה" :
                DriverSettings.Describe(p.PrinterName, p.DevMode);
            _summary.ForeColor = p.IsReady ? Color.DarkGreen : Color.DarkRed;
        }
        _loading = false;
    }

    void StoreCurrent()
    {
        if (_loading || Current is not { } p) return;
        p.Name = _name.Text.Trim();
        p.Group = _group.Text.Trim();
        p.PrinterName = (string?)_printer.SelectedItem ?? p.PrinterName;
        p.Fit = (FitMode)Math.Max(0, _fit.SelectedIndex);
        p.AutoRotate = _rotate.Checked;
        p.MirrorInApp = _mirror.Checked;
        p.DefaultCopies = (int)_copies.Value;
        p.Color = _color.Text.Trim();
        p.Notes = _notes.Text;
        int i = _list.SelectedIndex;
        _list.Items[i] = (p.IsReady ? "✔ " : "✖ ") + (string.IsNullOrEmpty(p.Group) ? "" : p.Group + " · ") + p.Name;
    }

    void EditDriver()
    {
        if (Current is not { } p) return;
        if (_printer.SelectedItem is not string printer) { MessageBox.Show(this, "קודם בוחרים מדפסת."); return; }
        try
        {
            var dm = DriverSettings.Edit(this, printer, p.PrinterName == printer ? p.DevMode : null);
            if (dm != null)
            {
                p.PrinterName = printer;
                p.DevMode = dm;
                ProfileStore.Save(_file);
                StoreCurrent();
                LoadCurrent();
            }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "שגיאה"); }
    }

    void AddProfile(PrintProfile p)
    {
        int at = _list.SelectedIndex >= 0 ? _list.SelectedIndex + 1 : _file.Profiles.Count;
        _file.Profiles.Insert(at, p);
        RefreshList(at);
        _name.Focus();
    }

    static PrintProfile Clone(PrintProfile c) => new()
    {
        Name = c.Name + " (עותק)", Group = c.Group, PrinterName = c.PrinterName, DevMode = c.DevMode, Fit = c.Fit,
        AutoRotate = c.AutoRotate, MirrorInApp = c.MirrorInApp, DefaultCopies = c.DefaultCopies, Notes = c.Notes, Color = c.Color,
    };

    void DeleteCurrent()
    {
        if (Current is not { } p) return;
        if (MessageBox.Show(this, $"למחוק את \"{p.Name}\"?", "מחיקה", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        int i = _list.SelectedIndex;
        _file.Profiles.RemoveAt(i);
        RefreshList(i);
    }

    void MoveProfile(int d)
    {
        int i = _list.SelectedIndex, j = i + d;
        if (i < 0 || j < 0 || j >= _file.Profiles.Count) return;
        (_file.Profiles[i], _file.Profiles[j]) = (_file.Profiles[j], _file.Profiles[i]);
        RefreshList(j);
    }

    void Export()
    {
        using var dlg = new SaveFileDialog { Filter = "Romeo Print profiles|*.json", FileName = "romeo-print-profiles.json" };
        if (dlg.ShowDialog(this) == DialogResult.OK) ProfileStore.Export(_file, dlg.FileName);
    }

    void Import()
    {
        using var dlg = new OpenFileDialog { Filter = "Romeo Print profiles|*.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var imported = ProfileStore.Import(dlg.FileName);
            if (MessageBox.Show(this, $"להחליף את כל הפרופילים ב-{imported.Profiles.Count} הפרופילים מהקובץ?", "ייבוא", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _file.Profiles.Clear();
            _file.Profiles.AddRange(imported.Profiles);
            RefreshList(0);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "שגיאה"); }
    }

    void AddMissingDefaults()
    {
        var defaults = ProfileStore.LoadDefaults();
        int added = 0;
        foreach (var d in defaults.Profiles)
        {
            if (_file.Profiles.Any(p => p.Name == d.Name && p.Group == d.Group)) continue;
            _file.Profiles.Add(d);
            added++;
        }
        RefreshList(_list.SelectedIndex);
        MessageBox.Show(this, added == 0 ? "כל פרופילי ברירת המחדל כבר קיימים." : $"נוספו {added} פרופילים.");
    }
}
