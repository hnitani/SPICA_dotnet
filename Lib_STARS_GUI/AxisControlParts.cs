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
