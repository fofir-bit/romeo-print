using System.Drawing;

namespace RomeoPrint;

public sealed class MainForm : Form
{
    static readonly Color Brand = ColorTranslator.FromHtml("#7A1F3D");
    static readonly Font Big = new("Segoe UI", 13f, FontStyle.Bold);
    static readonly Font Normal = new("Segoe UI", 11f);

    ProfileFile _profiles;
    PrintProfile? _selected;
    readonly List<DocumentSource> _docs = new();

    readonly FlowLayoutPanel _profilePanel = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8) };
    readonly ListBox _files = new() { Dock = DockStyle.Fill, Font = Normal, IntegralHeight = false, HorizontalScrollbar = true };
    readonly PictureBox _preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(245, 245, 245) };
    readonly Label _dropHint = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 14f), ForeColor = Color.Gray, Text = "גררו לכאן קובץ מקנבה\n(PDF / PNG / JPG)\n\nאו לחצו \"הוספת קובץ\"" };
    readonly Label _selectedLabel = new() { Dock = DockStyle.Top, Height = 40, Font = Big, TextAlign = ContentAlignment.MiddleRight, Text = "בחרו פרופיל הדפסה מהרשימה" };
    readonly Label _warning = new() { Dock = DockStyle.Top, Height = 44, Font = Normal, ForeColor = Color.DarkRed, TextAlign = ContentAlignment.MiddleRight };
    readonly NumericUpDown _copies = new() { Minimum = 1, Maximum = 999, Value = 1, Font = new Font("Segoe UI", 18f, FontStyle.Bold), Width = 110, TextAlign = HorizontalAlignment.Center };
    readonly Button _print = new() { Text = "הדפסה", Font = new Font("Segoe UI", 18f, FontStyle.Bold), Width = 220, Height = 60, BackColor = Brand, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
    readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 30, Font = Normal, TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.DimGray };

    public MainForm(string[] args)
    {
        Text = "Romeo Print – הדפסת ברכונים";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        Font = Normal;
        MinimumSize = new Size(1000, 680);
        Size = new Size(1250, 800);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;

        _profiles = ProfileStore.Load();
        BuildLayout();
        RebuildProfileButtons();

        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] f) AddFiles(f); };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && e.Control) DoPrint(); };
        Shown += async (_, _) =>
        {
            if (args.Length > 0) AddFiles(args);
            Updater.Cleanup();
            await CheckForUpdates(silent: true);
        };
    }

    void BuildLayout()
    {
        // Right side (RTL: Dock.Left appears on the right): profiles
        var profilesBox = new Panel { Dock = DockStyle.Left, Width = 360, BackColor = Color.FromArgb(250, 246, 247) };
        var profilesTitle = new Label { Dock = DockStyle.Top, Height = 44, Text = "  1. בחרו מה מדפיסים", Font = Big, ForeColor = Brand, TextAlign = ContentAlignment.MiddleRight };
        var manage = new Button { Dock = DockStyle.Bottom, Height = 40, Text = "ניהול פרופילים (מנהל)", FlatStyle = FlatStyle.Flat };
        manage.Click += (_, _) => OpenManager();
        var updates = new Button { Dock = DockStyle.Bottom, Height = 34, Text = $"גרסה {Updater.Current.ToString(3)} · עדכונים", FlatStyle = FlatStyle.Flat, ForeColor = Color.DimGray };
        var menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes };
        menu.Items.Add("בדיקת עדכונים עכשיו", null, async (_, _) => await CheckForUpdates(silent: false));
        menu.Items.Add("חזרה לגרסה הקודמת", null, (_, _) => RollbackVersion());
        updates.Click += (_, _) => menu.Show(updates, new Point(0, updates.Height));
        profilesBox.Controls.Add(_profilePanel);
        profilesBox.Controls.Add(profilesTitle);
        profilesBox.Controls.Add(manage);
        profilesBox.Controls.Add(updates);

        // Files + preview
        var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        var filesTitle = new Label { Dock = DockStyle.Top, Height = 40, Text = "2. הוסיפו את הקובץ", Font = Big, ForeColor = Brand, TextAlign = ContentAlignment.MiddleRight };
        var filesBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, FlowDirection = FlowDirection.RightToLeft };
        var add = new Button { Text = "הוספת קובץ…", Width = 140, Height = 36 };
        var remove = new Button { Text = "הסרה", Width = 90, Height = 36 };
        var clear = new Button { Text = "ניקוי הכל", Width = 110, Height = 36 };
        add.Click += (_, _) => BrowseFiles();
        remove.Click += (_, _) => RemoveSelectedFile();
        clear.Click += (_, _) => ClearFiles();
        filesBar.Controls.AddRange(new Control[] { add, remove, clear });

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel1 };
        Load += (_, _) => { try { split.SplitterDistance = 120; } catch { } };
        split.Panel1.Controls.Add(_files);
        var previewHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
        previewHost.Controls.Add(_preview);
        previewHost.Controls.Add(_dropHint);
        _dropHint.BringToFront();
        split.Panel2.Controls.Add(previewHost);
        _files.SelectedIndexChanged += (_, _) => ShowPreview();

        center.Controls.Add(split);
        center.Controls.Add(_warning);
        center.Controls.Add(filesBar);
        center.Controls.Add(filesTitle);

        // Bottom bar: copies + print
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 84, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 10, 12, 6), BackColor = Color.FromArgb(250, 250, 250) };
        var copiesLabel = new Label { Text = "3. כמות יחידות:", Font = Big, AutoSize = true, Margin = new Padding(6, 16, 6, 0), ForeColor = Brand };
        _copies.Margin = new Padding(6, 10, 20, 0);
        _print.Margin = new Padding(20, 2, 6, 0);
        _print.Click += (_, _) => DoPrint();
        bottom.Controls.AddRange(new Control[] { copiesLabel, _copies, _print });

        Controls.Add(center);
        Controls.Add(_selectedLabel);
        Controls.Add(profilesBox);
        Controls.Add(bottom);
        Controls.Add(_status);
        _selectedLabel.Padding = new Padding(12, 0, 12, 0);
        _status.Text = "קובץ פרופילים: " + ProfileStore.FilePath;
    }

    void RebuildProfileButtons()
    {
        _profilePanel.SuspendLayout();
        _profilePanel.Controls.Clear();
        foreach (var group in _profiles.Profiles.GroupBy(p => string.IsNullOrWhiteSpace(p.Group) ? "כללי" : p.Group))
        {
            _profilePanel.Controls.Add(new Label { Text = group.Key, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = Color.DimGray, AutoSize = false, Width = 320, Height = 28, TextAlign = ContentAlignment.BottomRight, Margin = new Padding(3, 10, 3, 2) });
            foreach (var p in group)
            {
                var c = SafeColor(p.Color);
                var b = new Button
                {
                    Text = p.IsReady ? p.Name : p.Name + "  (לא מוגדר)",
                    Tag = p,
                    Width = 320, Height = 50,
                    Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = p == _selected ? c : Color.White,
                    ForeColor = p == _selected ? Color.White : (p.IsReady ? c : Color.Gray),
                    TextAlign = ContentAlignment.MiddleRight,
                    Margin = new Padding(3, 3, 3, 3),
                };
                b.FlatAppearance.BorderColor = p.IsReady ? c : Color.LightGray;
                b.FlatAppearance.BorderSize = 2;
                b.Click += (_, _) => SelectProfile(p);
                _profilePanel.Controls.Add(b);
            }
        }
        _profilePanel.ResumeLayout();
    }

    static Color SafeColor(string hex) { try { return ColorTranslator.FromHtml(hex); } catch { return Brand; } }

    void SelectProfile(PrintProfile p)
    {
        _selected = p;
        _copies.Value = Math.Clamp(p.DefaultCopies, 1, 999);
        _selectedLabel.Text = p.IsReady
            ? $"נבחר: {p.Name}   |   מדפסת: {p.PrinterName}"
            : $"נבחר: {p.Name}  –  הפרופיל לא מוגדר עדיין. מנהל צריך להגדיר אותו ב\"ניהול פרופילים\".";
        _selectedLabel.ForeColor = p.IsReady ? Color.Black : Color.DarkRed;
        RebuildProfileButtons();
        UpdateWarning();
    }

    void BrowseFiles()
    {
        using var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "קבצי הדפסה|" + string.Join(";", DocumentSource.Extensions.Select(e => "*" + e)) + "|כל הקבצים|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads",
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) AddFiles(dlg.FileNames);
    }

    void AddFiles(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        foreach (var path in paths)
        {
            if (!DocumentSource.IsSupported(path)) { errors.Add(Path.GetFileName(path) + " – סוג קובץ לא נתמך"); continue; }
            try
            {
                Cursor = Cursors.WaitCursor;
                var d = DocumentSource.Open(path);
                _docs.Add(d);
                _files.Items.Add($"{Path.GetFileName(path)}   ({d.PageCount} עמ')");
            }
            catch (Exception ex) { errors.Add(Path.GetFileName(path) + " – " + ex.Message); }
            finally { Cursor = Cursors.Default; }
        }
        if (_files.Items.Count > 0) _files.SelectedIndex = _files.Items.Count - 1;
        if (errors.Count > 0) MessageBox.Show(this, string.Join("\n", errors), "לא כל הקבצים נפתחו", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }

    void RemoveSelectedFile()
    {
        int i = _files.SelectedIndex;
        if (i < 0) return;
        _docs[i].Dispose();
        _docs.RemoveAt(i);
        _files.Items.RemoveAt(i);
        if (_files.Items.Count > 0) _files.SelectedIndex = Math.Min(i, _files.Items.Count - 1); else ShowPreview();
    }

    void ClearFiles()
    {
        foreach (var d in _docs) d.Dispose();
        _docs.Clear();
        _files.Items.Clear();
        ShowPreview();
    }

    void ShowPreview()
    {
        var old = _preview.Image;
        _preview.Image = null;
        old?.Dispose();
        int i = _files.SelectedIndex;
        _dropHint.Visible = i < 0;
        if (i >= 0)
        {
            try { _preview.Image = _docs[i].Preview(900); }
            catch (Exception ex) { _warning.Text = "לא ניתן להציג תצוגה מקדימה: " + ex.Message; }
        }
        UpdateWarning();
    }

    void UpdateWarning()
    {
        _warning.Text = "";
        if (_selected == null || _docs.Count == 0) return;
        var msgs = _docs.Select(d => PrintEngine.CheckFit(_selected, d)).Where(m => m != null).Distinct().ToList();
        _warning.Text = string.Join("  ", msgs);
    }

    void DoPrint()
    {
        if (_selected == null) { Say("קודם בוחרים פרופיל הדפסה (מימין)."); return; }
        if (!_selected.IsReady) { Say("הפרופיל הזה לא מוגדר עדיין. מנהל צריך להגדיר אותו ב\"ניהול פרופילים\"."); return; }
        if (_docs.Count == 0) { Say("לא נבחר קובץ להדפסה."); return; }

        int copies = (int)_copies.Value;
        int pages = _docs.Sum(d => d.PageCount) * copies;
        string files = _docs.Count == 1 ? Path.GetFileName(_docs[0].Path) : $"{_docs.Count} קבצים";
        var confirm = MessageBox.Show(this,
            $"להדפיס {files}\nפרופיל: {_selected.Name}\nמדפסת: {_selected.PrinterName}\nכמות: {copies} (סה\"כ {pages} דפים)",
            "אישור הדפסה", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        if (confirm != DialogResult.OK) return;

        _print.Enabled = false;
        Cursor = Cursors.WaitCursor;
        int ok = 0;
        try
        {
            foreach (var d in _docs)
            {
                _status.Text = "שולח להדפסה: " + Path.GetFileName(d.Path) + "…";
                Application.DoEvents();
                try
                {
                    int sent = PrintEngine.Print(_selected, d, copies);
                    JobLog.Write(_selected, d.Path, copies, sent, "OK");
                    ok++;
                }
                catch (Exception ex)
                {
                    JobLog.Write(_selected, d.Path, copies, 0, "ERROR: " + ex.Message);
                    Say($"ההדפסה של {Path.GetFileName(d.Path)} נכשלה:\n{ex.Message}");
                }
            }
            _status.Text = $"נשלחו להדפסה {ok} מתוך {_docs.Count} קבצים ({DateTime.Now:HH:mm}).";
            if (ok == _docs.Count) ClearFiles();
        }
        finally
        {
            _print.Enabled = true;
            Cursor = Cursors.Default;
        }
    }

    void OpenManager()
    {
        using var f = new ProfileManagerForm(_profiles);
        f.ShowDialog(this);
        _profiles = ProfileStore.Load();
        _selected = _profiles.Profiles.FirstOrDefault(p => p.Id == _selected?.Id);
        if (_selected != null) SelectProfile(_selected); else RebuildProfileButtons();
    }

    bool _updating;

    async Task CheckForUpdates(bool silent)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            var m = await Updater.CheckAsync();
            if (m == null) { if (!silent) Say($"זו הגרסה העדכנית ({Updater.Current.ToString(3)})."); return; }
            var ask = MessageBox.Show(this,
                $"יש גרסה חדשה: {m.Version} (מותקנת: {Updater.Current.ToString(3)})\n\n{m.Notes}\n\nלהתקין עכשיו? התוכנה תיסגר ותיפתח מחדש. הפרופילים נשמרים.",
                "עדכון ל-Romeo Print", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            if (ask != DialogResult.Yes) return;
            _print.Enabled = false;
            await Updater.InstallAsync(m, new Progress<int>(pct => _status.Text = $"מוריד עדכון… {pct}%"));
        }
        catch (Exception ex)
        {
            _print.Enabled = true;
            if (!silent) Say("בדיקת העדכונים נכשלה:\n" + ex.Message);
            else _status.Text = "לא ניתן לבדוק עדכונים כרגע: " + ex.Message;
        }
        finally { _updating = false; }
    }

    void RollbackVersion()
    {
        if (!Updater.CanRollback) { Say("אין גרסה קודמת שמורה במחשב."); return; }
        if (MessageBox.Show(this, "לחזור לגרסה הקודמת? התוכנה תיסגר ותיפתח מחדש.", "חזרה לגרסה קודמת", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try { Updater.Rollback(); } catch (Exception ex) { Say("החזרה נכשלה: " + ex.Message); }
    }

    void Say(string msg) => MessageBox.Show(this, msg, "Romeo Print", MessageBoxButtons.OK, MessageBoxIcon.Information,
        MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
}
