using Lib_STARS;
using System.Windows.Forms.DataVisualization.Charting;

namespace SimpleScanApp
{
    // 1 軸スキャンの実行、グラフ、結果の CSV 保存。
    public partial class Form1
    {
        const string ScanSeriesName = "scan";
        const string ScanAreaName = "main";

        private async void button_scan_Click(object sender, EventArgs e)
        {
            var scanAxis = axis;
            var scanCounter = counter;
            if (scanAxis == null || scanCounter == null || comboBox_scanch.SelectedIndex < 0) return;
            if (busy || scanRunning) return;

            var parameters = new ScanParameters(
                numericUpDown_start.Value, numericUpDown_end.Value, numericUpDown_step.Value, numericUpDown_scandwell.Value,
                (int)numericUpDown_backlash.Value);

            if (parameters.StepSize == 0 && parameters.StartPosition != parameters.EndPosition)
            {
                SetStatus("Step must not be zero.");
                if (!SuppressDialogs)
                {
                    MessageBox.Show(this, "Step must not be zero.", "Scan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            var newScanner = new SimpleScanner(scanAxis, scanCounter);
            newScanner.ScanStatusChanged += Scanner_ScanStatusChanged;
            newScanner.ScanResultAdded += Scanner_ScanResultAdded;
            scanner = newScanner;

            var cts = scanCts = new CancellationTokenSource();
            RebuildPlot();
            scanRunning = true;
            UpdateUiState();

            try
            {
                await newScanner.Scan(parameters, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // 中断はユーザーの操作なので、メッセージは出さない(状態表示は Canceled になる)。
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                cts.Dispose();
                scanCts = null;
                scanRunning = false;
                UpdateUiState();
            }
        }

        private void button_scanstop_Click(object sender, EventArgs e)
        {
            scanCts?.Cancel();
        }

        private void Scanner_ScanStatusChanged(object? sender, ScanStatusChangedEventArgs e)
        {
            textBox_scanstatus.Text = e.State switch
            {
                ScanState.Completed => "Completed",
                ScanState.Canceled => "Canceled",
                ScanState.Failed => $"Failed {e.Step + 1}/{e.TotalSteps}",
                ScanState.Backlash => "Backlash",
                _ => $"{e.State} {e.Step + 1}/{e.TotalSteps}"
            };
        }

        private void Scanner_ScanResultAdded(object? sender, ScanResultAddedEventArgs e)
        {
            AddPoint(e.Result);
        }

        #region Chart

        void InitChart()
        {
            chart_scan.ChartAreas.Clear();
            chart_scan.Series.Clear();
            chart_scan.Legends.Clear();

            var area = new ChartArea(ScanAreaName);
            area.AxisX.Title = "Position";
            area.AxisX.IsStartedFromZero = false;
            area.AxisX.LabelStyle.Format = "G6";
            area.AxisY.IsStartedFromZero = false;
            chart_scan.ChartAreas.Add(area);

            chart_scan.Series.Add(new Series(ScanSeriesName)
            {
                ChartType = SeriesChartType.Line,
                BorderWidth = 2,
                MarkerStyle = MarkerStyle.Circle,
                MarkerSize = 5,
                XValueType = ChartValueType.Double,
                YValueType = ChartValueType.Double
            });
        }

        double? ValueOf(ScanResult result)
        {
            int ch = comboBox_scanch.SelectedIndex;
            var list = checkBox_net.Checked ? result.NetCount : result.Count;
            return ch >= 0 && ch < list.Count ? list[ch] : null;
        }

        // 1 点の追加だけで済むので、結果が増えるたびに全体を作り直さない。
        void AddPoint(ScanResult result)
        {
            var value = ValueOf(result);
            if (value != null)
            {
                chart_scan.Series[ScanSeriesName].Points.AddXY((double)result.Position, value.Value);
            }
        }

        // チャンネルや Net / Count の切り替え、スキャンの開始時だけ全体を作り直す。
        void RebuildPlot()
        {
            var series = chart_scan.Series[ScanSeriesName];
            series.Points.Clear();
            chart_scan.ChartAreas[ScanAreaName].AxisY.Title = checkBox_net.Checked ? "Net count" : "Count";

            if (scanner == null) return;

            foreach (var result in scanner.ScanResults)
            {
                AddPoint(result);
            }
        }

        #endregion

        #region CSV

        private void button_savecsv_Click(object sender, EventArgs e)
        {
            var results = scanner?.ScanResults;
            if (results == null || results.Count == 0) return;

            using var dialog = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = ScanCsv.DefaultFileName(DateTime.Now),
                DefaultExt = "csv",
                AddExtension = true,
                OverwritePrompt = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                ScanCsv.Save(dialog.FileName, results);
                SetStatus($"Saved {results.Count} points to {dialog.FileName}");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ShowError(ex);
            }
        }

        #endregion
    }
}
