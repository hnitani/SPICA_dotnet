using Lib_STARS;

namespace SimpleScanApp
{
    // カウンターの選択と手動の計数。
    public partial class Form1
    {
        // Set: カウンターを初期化して使えるようにする。Modify: 解放して、ノードを選び直せる状態に戻す。
        private async void button_counterset_Click(object sender, EventArgs e)
        {
            await RunExclusiveAsync(async () =>
            {
                if (counter != null)
                {
                    DisposeCounter();
                    return;
                }

                if (starsConnection == null || !starsConnection.IsConnected) return;

                string? node = comboBox_counter.SelectedItem?.ToString();
                if (node == null)
                {
                    SetStatus("Select a counter node first.");
                    return;
                }

                var newCounter = new CounterNode(starsConnection, new CounterNode.CounterNodeConfig(node));
                bool ready;
                try
                {
                    ready = await newCounter.InitAsync();
                }
                catch
                {
                    newCounter.Dispose();
                    throw;
                }

                if (!ready)
                {
                    newCounter.Dispose();
                    SetStatus($"{node} did not respond as a counter. Check the node name.");
                    return;
                }

                counter = newCounter;
                counter.BusyChanged += Counter_BusyChanged;
                counter.ValueChanged += Counter_ValueChanged;
                counter.ReadyChanged += Node_ReadyChanged;
                counter.ErrorOccurred += Node_ErrorOccurred;

                FillChannelLists();
            });
        }

        void DisposeCounter()
        {
            var old = counter;
            counter = null;
            if (old == null) return;

            old.BusyChanged -= Counter_BusyChanged;
            old.ValueChanged -= Counter_ValueChanged;
            old.ReadyChanged -= Node_ReadyChanged;
            old.ErrorOccurred -= Node_ErrorOccurred;
            old.Dispose();

            textBox_counterbusy.Text = "";
            ClearChannelLists();
        }

        void ClearChannelLists()
        {
            suppressDisplayUpdate = true;
            try
            {
                comboBox_count1.Items.Clear();
                comboBox_count2.Items.Clear();
                comboBox_scanch.Items.Clear();
            }
            finally
            {
                suppressDisplayUpdate = false;
            }

            textBox_pulse1.Text = "";
            textBox_pulse2.Text = "";
            textBox_offset1.Text = "";
            textBox_offset2.Text = "";
        }

        // チャンネルの選択肢を作る。表示用の 2 つは先頭と 2 番目、スキャン用は保存してあったチャンネルを選ぶ。
        void FillChannelLists()
        {
            ClearChannelLists();
            if (counter == null) return;

            int channels = counter.ChNumber;
            var names = Enumerable.Range(0, channels).Select(i => $"Ch.{i:00}").ToArray();

            suppressDisplayUpdate = true;
            try
            {
                comboBox_count1.Items.AddRange(names);
                comboBox_count2.Items.AddRange(names);
                comboBox_scanch.Items.AddRange(names);

                if (channels > 0) comboBox_count1.SelectedIndex = 0;
                if (channels > 0) comboBox_count2.SelectedIndex = Math.Min(1, channels - 1);
                if (channels > 0) comboBox_scanch.SelectedIndex = Math.Min(settings.Scan.Channel, channels - 1);
            }
            finally
            {
                suppressDisplayUpdate = false;
            }

            CounterDisplayUpdate();
        }

        private void Counter_BusyChanged(object? sender, BusyChangedEventArgs e)
        {
            OnUi(() => textBox_counterbusy.Text = e.IsBusy ? "Busy" : "Ready");
        }

        private void Counter_ValueChanged(object? sender, CounterNode.ValueChangedEventArgs e)
        {
            OnUi(CounterDisplayUpdate);
        }

        private async void button_count_Click(object sender, EventArgs e)
        {
            var target = counter;
            if (target == null) return;
            await RunExclusiveAsync(() => target.Count(numericUpDown_countdwell.Value));
        }

        private async void button_countoffset_Click(object sender, EventArgs e)
        {
            var target = counter;
            if (target == null) return;
            await RunExclusiveAsync(() => target.CountOffset(numericUpDown_countdwell.Value));
        }

        private void button_counterstop_Click(object sender, EventArgs e)
        {
            try
            {
                counter?.Stop();
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }

        private void comboBox_count1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            CounterDisplayUpdate();
        }

        private void radioButton_net_CheckedChanged(object? sender, EventArgs e)
        {
            CounterDisplayUpdate();
        }

        // 選択されたチャンネルの値を表示する。選択がない・範囲外のときは空欄にする。
        void CounterDisplayUpdate()
        {
            if (suppressDisplayUpdate) return;

            var target = counter;
            if (target == null)
            {
                return;
            }

            var pulse = radioButton_gross.Checked ? target.Pulse : target.NetPulse;
            var offset = target.Offset;

            static string Show<T>(IReadOnlyList<T> list, int index) => index >= 0 && index < list.Count ? $"{list[index]}" : "";

            textBox_pulse1.Text = Show(pulse, comboBox_count1.SelectedIndex);
            textBox_pulse2.Text = Show(pulse, comboBox_count2.SelectedIndex);
            textBox_offset1.Text = Show(offset, comboBox_count1.SelectedIndex);
            textBox_offset2.Text = Show(offset, comboBox_count2.SelectedIndex);
        }
    }
}
