namespace Lib_STARS_GUI
{
    /// <summary>数値を 1 つ入力するダイアログ。OK で閉じたら <see cref="Value"/> を使う。</summary>
    internal sealed class ValueInputDialog : Form
    {
        readonly NumericUpDown input = new()
        {
            Location = new Point(12, 36),
            Size = new Size(216, 23),
            TextAlign = HorizontalAlignment.Right,
        };

        public decimal Value => input.Value;

        /// <param name="title">ウィンドウの見出し。</param>
        /// <param name="prompt">入力欄の上に出す説明。</param>
        /// <param name="currentValue">開いたときに入れておく値。</param>
        /// <param name="okText">実行ボタンの文字。</param>
        public ValueInputDialog(string title, string prompt, decimal currentValue,
            decimal minimum, decimal maximum, int decimalPlaces = 0, string okText = "OK")
        {
            SuspendLayout();

            var label = new Label { Text = prompt, Location = new Point(12, 12), AutoSize = true };

            input.DecimalPlaces = Math.Max(0, decimalPlaces);
            input.Minimum = minimum;
            input.Maximum = maximum;
            input.Value = Math.Clamp(currentValue, minimum, maximum);

            var ok = new Button { Text = okText, DialogResult = DialogResult.OK, Location = new Point(72, 72), Size = new Size(75, 25) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(153, 72), Size = new Size(75, 25) };

            Controls.AddRange(new Control[] { label, input, ok, cancel });

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(240, 109);
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AcceptButton = ok;
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();

            // そのまま入力して上書きできるように、現在の値を選択した状態で開く。
            Shown += (_, _) =>
            {
                input.Focus();
                input.Select(0, input.Text.Length);
            };
        }
    }
}
