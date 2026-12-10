using Lib_STARS;

namespace SimpleScanApp
{
    // 軸の選択(親ノード・子ノード)と手動の移動。
    public partial class Form1
    {
        CancellationTokenSource? axisListCts;

        // 親ノードを選ぶたびに GetMotorList で子ノードの一覧を取得する。
        // 続けて選択を変えたとき、先に出した要求の返答が後から届いて上書きしないよう、前の要求は取り消す。
        private async void comboBox_axisparent_SelectedIndexChanged(object? sender, EventArgs e)
        {
            axisListCts?.Cancel();
            var cts = axisListCts = new CancellationTokenSource();

            comboBox_axischild.Items.Clear();
            comboBox_axischild.Text = "";

            string? parent = comboBox_axisparent.SelectedItem?.ToString();
            var driver = starsConnection;
            if (parent == null || driver == null || !driver.IsConnected) return;

            try
            {
                // 応答は "@GetMotorList ch0 ch1 ..." か "@GetMotorList Er: Bad command or parameter"(後者は Status が Error)
                var reply = await driver.RequestAsync(parent, "GetMotorList", cancellationToken: cts.Token);
                if (cts.IsCancellationRequested || !reply.IsSuccess) return;

                string[] channels = reply.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                comboBox_axischild.Items.AddRange(channels);

                // 保存してあった子ノードは、保存時と同じ親ノードのときだけ復元する。
                string? savedChild = parent == settings.Devices.AxisParentNode ? settings.Devices.AxisChildNode : null;
                RestoreSelection(comboBox_axischild, savedChild);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                SetStatus($"Could not get the motor list: {ex.Message}");
            }
        }

        // 選択から軸のノード名("親.子")を組み立てる。親が未選択なら null。
        string? BuildAxisNode()
        {
            string? node = comboBox_axisparent.SelectedItem?.ToString();
            if (node == null) return null;

            if (radioButton_axischild_list.Checked && comboBox_axischild.SelectedItem != null)
            {
                node += "." + comboBox_axischild.SelectedItem;
            }
            else if (radioButton_axischild_manual.Checked && textBox_axischild.Text.Trim() != "")
            {
                node += "." + textBox_axischild.Text.Trim();
            }

            return node;
        }

        // Set: 軸を初期化して使えるようにする。Modify: 軸を解放して、ノードを選び直せる状態に戻す。
        private async void button_axisset_Click(object sender, EventArgs e)
        {
            await RunExclusiveAsync(async () =>
            {
                if (axis != null)
                {
                    DisposeAxis();
                    return;
                }

                if (starsConnection == null || !starsConnection.IsConnected) return;

                string? node = BuildAxisNode();
                if (node == null)
                {
                    SetStatus("Select an axis node first.");
                    return;
                }

                var newAxis = new AxisNode(starsConnection, new AxisNode.AxisNodeConfig(node, (int)numericUpDown_decimals.Value));
                bool ready;
                try
                {
                    ready = await newAxis.InitAsync();
                }
                catch
                {
                    newAxis.Dispose();
                    throw;
                }

                if (!ready)
                {
                    newAxis.Dispose();
                    SetStatus($"{node} did not respond as an axis. Check the node name.");
                    return;
                }

                axis = newAxis;
                axis.ValueChanged += Axis_ValueChanged;
                axis.BusyChanged += Axis_BusyChanged;
                axis.ReadyChanged += Node_ReadyChanged;
                axis.ErrorOccurred += Node_ErrorOccurred;

                ApplyAxisDecimalPlaces((int)numericUpDown_decimals.Value);

                await axis.GetPresentValueAsync();
            });
        }

        // 軸を確定したとき、位置を入力する欄(ABS、相対、スキャンの Start / End / Step)の小数点以下の桁数を軸の設定に合わせる。
        // 表示より細かい値が残っていると、表示と実際のスキャン位置がずれるので、新しい桁数に丸める。
        void ApplyAxisDecimalPlaces(int decimals)
        {
            foreach (var control in new[] { numericUpDown_abs, numericUpDown_rel, numericUpDown_start, numericUpDown_end, numericUpDown_step })
            {
                control.DecimalPlaces = decimals;
                control.Value = Math.Clamp(Math.Round(control.Value, decimals, MidpointRounding.AwayFromZero), control.Minimum, control.Maximum);
            }
        }

        void DisposeAxis()
        {
            var old = axis;
            axis = null;
            if (old == null) return;

            old.ValueChanged -= Axis_ValueChanged;
            old.BusyChanged -= Axis_BusyChanged;
            old.ReadyChanged -= Node_ReadyChanged;
            old.ErrorOccurred -= Node_ErrorOccurred;
            old.Dispose();

            textBox_pv.Text = "";
            textBox_axisbusy.Text = "";
        }

        private void Axis_ValueChanged(object? sender, AxisNode.ValueChangedEventArgs e)
        {
            OnUi(() => textBox_pv.Text = $"{e.Value}");
        }

        private void Axis_BusyChanged(object? sender, BusyChangedEventArgs e)
        {
            OnUi(() => textBox_axisbusy.Text = e.IsBusy ? "Busy" : "Ready");
        }

        // 軸・カウンター共通: 再接続による再初期化などで準備の状態が変わったとき。
        private void Node_ReadyChanged(object? sender, EventArgs e)
        {
            OnUi(UpdateUiState);
        }

        private void Node_ErrorOccurred(object? sender, ErrorOccurredEventArgs e)
        {
            SetStatus(e.Message);
        }

        private async void button_moveabs_Click(object sender, EventArgs e)
        {
            var target = axis;
            if (target == null) return;
            await RunExclusiveAsync(() => target.MoveABS(numericUpDown_abs.Value));
        }

        private async void button_ccw_Click(object sender, EventArgs e)
        {
            var target = axis;
            if (target == null) return;
            await RunExclusiveAsync(() => target.MoveREL(numericUpDown_rel.Value * -1));
        }

        private async void button_cw_Click(object sender, EventArgs e)
        {
            var target = axis;
            if (target == null) return;
            await RunExclusiveAsync(() => target.MoveREL(numericUpDown_rel.Value));
        }

        private void button_axisstop_Click(object sender, EventArgs e)
        {
            try
            {
                axis?.Stop();
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }
    }
}
