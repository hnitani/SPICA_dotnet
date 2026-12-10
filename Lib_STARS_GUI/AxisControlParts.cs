using System.Reflection;
using Lib_STARS;

namespace Lib_STARS_GUI
{
    /// <summary>1 軸分の現在値表示と、絶対移動・相対移動・停止の操作パネル。</summary>
    public partial class AxisControlParts : UserControl
    {
        AxisNode? axis;
        AxisConfig param = new();

        readonly System.Windows.Forms.Timer timer = new() { Interval = 200 };

        public string AxisName => param.AxisName;
        public string NodeName => param.NodeName;
        public decimal PresentValue => axis?.PresentValue ?? 0m;
        public string UnitLabel => param.UnitLabel;
        public int DecimalPlaces => param.DecimalPlaces;

        public AxisControlParts()
        {
            InitializeComponent();

            // CheckedChanged は起動時の反映でも発生するので、操作による変更だけを拾える Click を使う。
            radioButton_spdH.Click += (_, _) => SelectSpeed(AxisSpeed.High);
            radioButton_spdM.Click += (_, _) => SelectSpeed(AxisSpeed.Middle);
            radioButton_spdL.Click += (_, _) => SelectSpeed(AxisSpeed.Low);

            // ダブルクリックでその速度の値を設定する。
            EnableDoubleClick(radioButton_spdH);
            EnableDoubleClick(radioButton_spdM);
            EnableDoubleClick(radioButton_spdL);
            radioButton_spdH.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.High); };
            radioButton_spdM.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.Middle); };
            radioButton_spdL.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.Low); };

            // 現在値の表示欄をダブルクリックするとプリセットする。
            textBox1.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) Preset(); };

            timer.Tick += (_, _) => UpdateDisp();
            Disposed += (_, _) =>
            {
                timer.Dispose();
                axis?.Dispose();
            };
        }

        public async Task InitializeAsync(StarsConnection stars, AxisConfig config)
        {
            param = config;

            groupBox1.Enabled = false;
            groupBox1.Text = param.AxisName;
            label1.Text = param.UnitLabel;
            numericUpDown6.DecimalPlaces = param.DecimalPlaces;
            numericUpDown8.DecimalPlaces = param.DecimalPlaces;

            axis = new AxisNode(stars, new AxisNode.AxisNodeConfig(param.NodeName, param.DecimalPlaces, param.AxisName));

            try
            {
                bool ok = await axis.InitAsync();
                if (IsDisposed) return;

                if (ok)
                {
                    numericUpDown8.Value = Math.Clamp(axis.PresentValue, numericUpDown8.Minimum, numericUpDown8.Maximum);
                    await ShowSelectedSpeedAsync();
                    if (IsDisposed) return;
                }
                else
                {
                    groupBox1.Text = $"{param.AxisName} (no response from {param.NodeName})";
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                MessageBox.Show($"{param.AxisName}: {ex.Message}");
            }

            timer.Start();
        }

        void UpdateDisp()
        {
            if (axis == null) return;

            groupBox1.Enabled = axis.IsReady && !axis.IsBusy;
            if (axis.IsReady)
            {
                groupBox1.Text = param.AxisName;
            }
            textBox1.Text = axis.PresentValue.ToString($"F{param.DecimalPlaces}");
        }

        // 装置で選ばれている速度をラジオボタンに反映する。
        // 速度の選択に対応していない軸(PM16C-04 / 04S など)では、ラジオボタンを無効にする。
        async Task ShowSelectedSpeedAsync()
        {
            if (axis == null) return;

            AxisSpeed? selected = null;
            try
            {
                selected = await axis.GetSelectedSpeedAsync();
            }
            catch (Exception ex) when (ex is StarsCommandException or TimeoutException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
            if (IsDisposed) return;

            radioButton_spdH.Checked = selected == AxisSpeed.High;
            radioButton_spdM.Checked = selected == AxisSpeed.Middle;
            radioButton_spdL.Checked = selected == AxisSpeed.Low;
            radioButton_spdH.Enabled = radioButton_spdM.Enabled = radioButton_spdL.Enabled = selected != null;
        }

        private async void SelectSpeed(AxisSpeed speed)
        {
            if (axis == null) return;

            try
            {
                await axis.SelectSpeedAsync(speed);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                MessageBox.Show($"{param.AxisName}: {ex.Message}");

                // 変更できなかったので、装置の状態に表示を戻す。
                await ShowSelectedSpeedAsync();
            }
        }

        // RadioButton は既定ではダブルクリックのイベントが発生せず、有効にする公開 API もない。
        static void EnableDoubleClick(RadioButton radioButton)
        {
            typeof(Control)
                .GetMethod("SetStyle", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(radioButton, new object[] { ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true });
        }

        private async void EditSpeed(AxisSpeed speed)
        {
            if (axis == null) return;

            try
            {
                int current = await axis.GetSpeedAsync(speed);
                if (IsDisposed) return;

                // 設定できる範囲は装置によるので、ここでは絞らずに装置側の判定に任せる。
                using var dialog = new ValueInputDialog(param.AxisName, $"{speed} speed:", current, 0, int.MaxValue);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                await axis.SetSpeedAsync(speed, (int)dialog.Value);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                MessageBox.Show($"{param.AxisName}: {ex.Message}");
            }
        }

        // 軸は動かさず、現在位置の値を書き換える。
        private async void Preset()
        {
            if (axis == null) return;

            using var dialog = new ValueInputDialog(param.AxisName, $"Preset present value ({param.UnitLabel}):", axis.PresentValue,
                numericUpDown8.Minimum, numericUpDown8.Maximum, param.DecimalPlaces, "Preset");
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                await axis.PresetValueAsync(dialog.Value);

                // 装置が通知しなくても表示が追従するように、読み直す。
                await axis.GetPresentValueAsync();
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                MessageBox.Show($"{param.AxisName}: {ex.Message}");
            }
        }

        private async void Motor_Move(decimal value)
        {
            if (axis == null) return;

            try
            {
                await axis.MoveABS(value);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                MessageBox.Show($"{param.AxisName}: {ex.Message}");
            }
        }

        private void Button12_Click(object? sender, EventArgs e)
        {
            //ABS
            Motor_Move(numericUpDown8.Value);
        }

        private void Button10_Click(object? sender, EventArgs e)
        {
            //theta CCW
            Motor_Move(PresentValue - numericUpDown6.Value);
        }

        private void Button8_Click(object? sender, EventArgs e)
        {
            //theta CW
            Motor_Move(PresentValue + numericUpDown6.Value);
        }

        private void Button15_Click(object? sender, EventArgs e)
        {
            try
            {
                axis?.Stop();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{param.AxisName}: {ex.Message}");
            }
        }
    }
}
