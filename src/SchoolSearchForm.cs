// 학교 찾기 창 (NEIS 학교기본정보)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BaejeongFlip
{
    // ───────────────────────── 학교 찾기 창 ─────────────────────────
    class SchoolSearchForm : Form
    {
        public InfoService.SchoolHit Picked;
        readonly string neisKey;
        readonly TextBox tName;
        readonly ListView list;
        readonly Label status;
        readonly Button ok;

        public SchoolSearchForm(string neisKey, string initial)
        {
            this.neisKey = neisKey;
            Text = "학교 찾기";
            Font = new Font("Malgun Gothic", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 400);

            var lbl = new Label { Text = "학교 이름", Left = 14, Top = 17, AutoSize = true };
            tName = new TextBox { Left = 90, Top = 14, Width = 420, Text = initial };
            var find = new Button { Text = "찾기", Left = 520, Top = 12, Width = 106, Height = 28 };
            list = new ListView { Left = 14, Top = 50, Width = 612, Height = 270, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            list.Columns.Add("학교", 170);
            list.Columns.Add("교육청", 150);
            list.Columns.Add("주소", 270);
            status = new Label { Left = 14, Top = 328, Width = 612, Height = 22, ForeColor = SystemColors.GrayText,
                                 Text = "학교 이름의 일부만 입력해도 됩니다. 예: 배정고" };
            ok = new Button { Text = "선택", Left = 448, Top = 356, Width = 85, Height = 32, Enabled = false };
            var cancel = new Button { Text = "취소", Left = 541, Top = 356, Width = 85, Height = 32, DialogResult = DialogResult.Cancel };

            find.Click += (s, e) => Search();
            tName.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
            list.SelectedIndexChanged += (s, e) => ok.Enabled = list.SelectedItems.Count > 0;
            list.DoubleClick += (s, e) => Pick();
            ok.Click += (s, e) => Pick();
            Controls.AddRange(new Control[] { lbl, tName, find, list, status, ok, cancel });
            CancelButton = cancel;
            Shown += (s, e) => { tName.Focus(); if (tName.Text.Length > 0) Search(); };
        }

        void Search()
        {
            string name = tName.Text.Trim();
            if (name.Length < 2) { status.Text = "학교 이름을 두 글자 이상 입력하세요."; return; }
            list.Items.Clear();
            ok.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                var hits = InfoService.SearchSchools(name, neisKey);
                foreach (var h in hits)
                {
                    var it = new ListViewItem(new[] { h.Name, h.AtptName, h.Address }) { Tag = h };
                    list.Items.Add(it);
                }
                if (hits.Count == 0) status.Text = "찾은 학교가 없습니다. 이름을 다르게 입력해 보세요. (예: \"배정고등학교\" 대신 \"배정고\")";
                else
                {
                    status.Text = hits.Count + "곳을 찾았습니다. 학교를 고르고 [선택]을 누르세요." +
                                  (string.IsNullOrEmpty(neisKey) ? " (인증키가 없어 최대 5곳까지만 보여 줍니다)" : "");
                    list.Items[0].Selected = true;
                    list.Focus();
                }
            }
            catch (Exception ex) { status.Text = "찾지 못했습니다: " + ex.Message; }
            finally { Cursor = Cursors.Default; }
        }

        void Pick()
        {
            if (list.SelectedItems.Count == 0) return;
            Picked = list.SelectedItems[0].Tag as InfoService.SchoolHit;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
