using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PEPlugin;
using PEPlugin.Pmx;

namespace BoneGroupSync
{
    public class SyncForm : Form
    {
        private readonly IPEConnector connector;
        private IPXPmx source;

        private readonly TextBox pathBox = new TextBox { ReadOnly = true, Dock = DockStyle.Fill };
        private readonly Button browseButton = new Button { Text = "参照...", AutoSize = true };
        private readonly CheckedListBox frameList = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        private readonly Button allButton = new Button { Text = "すべて選択", AutoSize = true };
        private readonly Button noneButton = new Button { Text = "すべて解除", AutoSize = true };
        private readonly CheckBox exactBox = new CheckBox { Text = "表示枠を", AutoSize = true, Checked = true };
        private readonly Label exactName = new Label();
        private readonly CheckBox alignBox = new CheckBox { Text = "表示枠自体の並び順も", AutoSize = true, Checked = true };
        private readonly Label alignName = new Label();
        private readonly CheckBox removeEmptiedBox = new CheckBox { Text = "ボーンの移動で空になった表示枠を削除する", AutoSize = true, Checked = true };
        private readonly Button runButton = new Button { Text = "実行", AutoSize = true, Enabled = false };
        private readonly Button closeButton = new Button { Text = "閉じる", AutoSize = true, DialogResult = DialogResult.Cancel };
        private readonly Label statusLabel = new Label { Text = "結果", AutoSize = true };
        private readonly TextBox resultBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };

        public SyncForm(IPEConnector connector)
        {
            this.connector = connector;

            Text = Plugin.MenuText;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(560, 600);
            MinimumSize = new Size(560, 480);
            StartPosition = FormStartPosition.CenterScreen;
            ShowIcon = false;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AllowDrop = true;
            CancelButton = closeButton;

            var fileRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fileRow.Controls.Add(pathBox, 0, 0);
            fileRow.Controls.Add(browseButton, 1, 0);

            var selectRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
            selectRow.Controls.Add(allButton);
            selectRow.Controls.Add(noneButton);

            var runRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
            runRow.Controls.Add(runButton);
            runRow.Controls.Add(closeButton);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddRow(layout, new Label { Text = "サンプル(並び順のコピー元のPMXファイル。ドラッグ&ドロップも可)", AutoSize = true, UseMnemonic = false }, 0);
            AddRow(layout, fileRow, 0);
            AddRow(layout, new Label { Text = "並び順を揃えたい表示枠", AutoSize = true }, 0);
            AddRow(layout, frameList, 60);
            AddRow(layout, selectRow, 0);
            AddRow(layout, OptionRow(exactBox, exactName, "と全く同じにする(余ったボーンは「_余ったボーン」へ移動)"), 0);
            AddRow(layout, OptionRow(alignBox, alignName, "に合わせる"), 0);
            AddRow(layout, removeEmptiedBox, 0);
            AddRow(layout, runRow, 0);
            statusLabel.Font = new Font(Font, FontStyle.Bold);
            AddRow(layout, statusLabel, 0);
            AddRow(layout, resultBox, 40);
            Controls.Add(layout);
            SetSourceName(null);

            browseButton.Click += delegate { Browse(); };
            allButton.Click += delegate { SetAll(true); };
            noneButton.Click += delegate { SetAll(false); };
            runButton.Click += delegate { Execute(); };
            CheckOwnModel();
            DragEnter += (s, e) => e.Effect = DroppedPmx(e) == null ? DragDropEffects.None : DragDropEffects.Copy;
            DragDrop += (s, e) => { var path = DroppedPmx(e); if (path != null) LoadSource(path); };
        }

        public bool CanRun { get { return runButton.Enabled; } }

        /// <summary>自モデルが開かれているかを調べ、なければ見出しで知らせる</summary>
        private bool CheckOwnModel()
        {
            // 起動直後や新規作成の状態でも「センター」が1本あるので、ボーンの有無だけでは判定できない
            var own = connector.Pmx.GetCurrentState();
            if (!string.IsNullOrEmpty(connector.Pmx.CurrentPath) || own.Vertex.Count > 0 || own.Bone.Count > 1) return true;
            SetStatus("モデルが開かれていません。PMXEditorでモデルを開いてから実行してください", true);
            return false;
        }

        /// <summary>モデル名だけ色を変えるため、チェックボックスの続きをラベルで並べる。ラベルを押しても切り替わる</summary>
        private static Control OptionRow(CheckBox box, Label name, string suffix)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            box.Margin = new Padding(3, 3, 0, 3);
            row.Controls.Add(box);
            foreach (var label in new[] { name, new Label { Text = suffix } })
            {
                label.AutoSize = true;
                label.UseMnemonic = false;
                label.Margin = Padding.Empty;
                label.Anchor = AnchorStyles.None;
                EventHandler toggle = delegate { box.Focus(); box.Checked = !box.Checked; };
                label.Click += toggle;
                label.DoubleClick += toggle;
                row.Controls.Add(label);
            }
            name.TextChanged += delegate { box.AccessibleName = box.Text + name.Text + suffix; };
            return row;
        }

        /// <summary>オプションの文言にサンプルのモデル名を入れる。読み込み前や名前が空なら「サンプル」とする</summary>
        private void SetSourceName(string name)
        {
            var loaded = !string.IsNullOrWhiteSpace(name);
            name = loaded ? name.Trim() : "サンプル";
            // 長い名前は文末が画面からはみ出すので省略する
            var letters = new StringInfo(name);
            if (letters.LengthInTextElements > 15) name = letters.SubstringByTextElements(0, 15) + "…";
            exactName.Text = alignName.Text = name;
            exactName.ForeColor = alignName.ForeColor = loaded ? Color.Blue : SystemColors.ControlText;
        }

        private static void AddRow(TableLayoutPanel layout, Control control, float percent)
        {
            layout.RowStyles.Add(percent > 0 ? new RowStyle(SizeType.Percent, percent) : new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
        }

        private static string DroppedPmx(DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            return files == null ? null : files.FirstOrDefault(f => f.EndsWith(".pmx", StringComparison.OrdinalIgnoreCase));
        }

        private void Browse()
        {
            using (var dialog = new OpenFileDialog { Filter = "PMXファイル (*.pmx)|*.pmx", Title = "サンプルを選択" })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) LoadSource(dialog.FileName);
            }
        }

        public void LoadSource(string path)
        {
            source = null;
            SetSourceName(null);
            runButton.Enabled = false;
            frameList.Items.Clear();
            pathBox.Text = path;
            resultBox.Clear();
            SetStatus("結果", false);
            try
            {
                var model = PEStaticBuilder.Pmx.Pmx();
                model.FromFile(path);
                var ownNames = new HashSet<string>(connector.Pmx.GetCurrentState().Node.Select(f => f.Name), StringComparer.Ordinal);
                // Rootと表情はNodeに含まれないので、選択肢には出ない
                foreach (var frame in model.Node)
                {
                    frameList.Items.Add(frame.Name + " (" + FrameSync.BonesOf(frame).Count() + "ボーン"
                        + (ownNames.Contains(frame.Name) ? "" : "、新しく作成") + ")", false);
                }
                source = model;
                SetSourceName(model.ModelInfo.ModelName);
                runButton.Enabled = CheckOwnModel() && frameList.Items.Count > 0;
                if (frameList.Items.Count == 0) resultBox.Text = "サンプルに、Rootと表情以外の表示枠がありません。";
            }
            catch (Exception ex)
            {
                SetStatus("サンプルを読み込めませんでした", true);
                resultBox.Text = Path.GetFileName(path) + "\r\n" + ex.Message;
            }
        }

        public void SetAll(bool value)
        {
            for (var i = 0; i < frameList.Items.Count; i++) frameList.SetItemChecked(i, value);
        }

        public void Execute()
        {
            if (source == null || !CheckOwnModel()) return;
            var selected = frameList.CheckedIndices.Cast<int>().ToList();
            if (selected.Count == 0)
            {
                SetStatus("表示枠を1つ以上選んでください", true);
                resultBox.Clear();
                return;
            }
            try
            {
                var own = connector.Pmx.GetCurrentState();
                var options = new SyncOptions { Exact = exactBox.Checked, AlignFrames = alignBox.Checked, RemoveEmptied = removeEmptiedBox.Checked };
                var result = FrameSync.Apply(own, source, selected, options, PEStaticBuilder.Pmx);
                if (result.Errors.Count == 0)
                {
                    // PmxUpdateObject.Nodeを指定した部分更新は、0.2.7.3では何も反映されない。
                    // 全体を書き戻しても表示枠以外が変わらないことは、HostTestでバイト単位で確認している
                    connector.Pmx.Update(own);
                    connector.Form.UpdateList(PEPlugin.Pmd.UpdateObject.Node);
                }
                ShowResult(result);
            }
            catch (Exception ex)
            {
                SetStatus("エラーが発生しました", true);
                resultBox.Text = ex.ToString();
            }
        }

        private void ShowResult(SyncResult result)
        {
            if (result.Errors.Count > 0)
            {
                SetStatus("実行できませんでした(モデルは変更していません)", true);
                resultBox.Text = string.Join("\r\n", result.Errors);
                return;
            }
            var lines = new List<string>();
            if (result.Warnings.Count > 0)
            {
                lines.Add("【確認事項】");
                lines.AddRange(result.Warnings);
            }
            if (result.Infos.Count > 0)
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add("【変更内容】");
                lines.AddRange(result.Infos);
            }
            SetStatus(result.Warnings.Count > 0
                ? "完了しました(確認事項が" + result.Warnings.Count + "件あります)"
                : "完了しました", false);
            resultBox.Text = string.Join("\r\n", lines);
        }

        /// <summary>結果はダイアログを出さず、結果欄の見出しで知らせる</summary>
        private void SetStatus(string text, bool failed)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = failed ? Color.Firebrick : SystemColors.ControlText;
        }
    }
}