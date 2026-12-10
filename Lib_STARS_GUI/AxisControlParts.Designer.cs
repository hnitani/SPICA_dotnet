namespace Lib_STARS_GUI
{
    partial class AxisControlParts
    {
        /// <summary> 
        /// 必要なデザイナー変数です。
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary> 
        /// 使用中のリソースをすべてクリーンアップします。
        /// </summary>
        /// <param name="disposing">マネージド リソースを破棄する場合は true を指定し、その他の場合は false を指定します。</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region コンポーネント デザイナーで生成されたコード

        /// <summary> 
        /// デザイナー サポートに必要なメソッドです。このメソッドの内容を 
        /// コード エディターで変更しないでください。
        /// </summary>
        private void InitializeComponent()
        {
            groupBox_axis = new GroupBox();
            label_unit = new Label();
            button_cw = new Button();
            textBox_value = new TextBox();
            numericUpDown_step = new NumericUpDown();
            numericUpDown_target = new NumericUpDown();
            button_ccw = new Button();
            button_abs = new Button();
            button_stop = new Button();
            radioButton_spdH = new RadioButton();
            radioButton_spdM = new RadioButton();
            radioButton_spdL = new RadioButton();
            label_status = new Label();
            groupBox_axis.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_step).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_target).BeginInit();
            SuspendLayout();
            // 
            // groupBox_axis
            // 
            groupBox_axis.Controls.Add(radioButton_spdL);
            groupBox_axis.Controls.Add(radioButton_spdM);
            groupBox_axis.Controls.Add(radioButton_spdH);
            groupBox_axis.Controls.Add(label_unit);
            groupBox_axis.Controls.Add(button_cw);
            groupBox_axis.Controls.Add(textBox_value);
            groupBox_axis.Controls.Add(numericUpDown_step);
            groupBox_axis.Controls.Add(numericUpDown_target);
            groupBox_axis.Controls.Add(button_ccw);
            groupBox_axis.Controls.Add(button_abs);
            groupBox_axis.Font = new Font("MS UI Gothic", 14.25F, FontStyle.Regular, GraphicsUnit.Point, 128);
            groupBox_axis.Location = new Point(5, 5);
            groupBox_axis.Margin = new Padding(5);
            groupBox_axis.Name = "groupBox_axis";
            groupBox_axis.Padding = new Padding(5);
            groupBox_axis.Size = new Size(862, 66);
            groupBox_axis.TabIndex = 42;
            groupBox_axis.TabStop = false;
            groupBox_axis.Text = "AxisName";
            // 
            // label_unit
            // 
            label_unit.AutoSize = true;
            label_unit.Location = new Point(128, 31);
            label_unit.Name = "label_unit";
            label_unit.Size = new Size(55, 19);
            label_unit.TabIndex = 38;
            label_unit.Text = "label_unit";
            // 
            // button_cw
            // 
            button_cw.Font = new Font("MS UI Gothic", 12F);
            button_cw.Location = new Point(608, 27);
            button_cw.Margin = new Padding(5);
            button_cw.Name = "button_cw";
            button_cw.Size = new Size(77, 26);
            button_cw.TabIndex = 34;
            button_cw.Text = "CW";
            button_cw.UseVisualStyleBackColor = true;
            button_cw.Click += ButtonCw_Click;
            // 
            // textBox_value
            // 
            textBox_value.Font = new Font("MS UI Gothic", 14.25F, FontStyle.Bold, GraphicsUnit.Point, 128);
            textBox_value.Location = new Point(11, 28);
            textBox_value.Margin = new Padding(5);
            textBox_value.Name = "textBox_value";
            textBox_value.ReadOnly = true;
            textBox_value.Size = new Size(109, 26);
            textBox_value.TabIndex = 2;
            textBox_value.TabStop = false;
            textBox_value.TextAlign = HorizontalAlignment.Right;
            // 
            // numericUpDown_step
            // 
            numericUpDown_step.Location = new Point(488, 28);
            numericUpDown_step.Margin = new Padding(5);
            numericUpDown_step.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown_step.Name = "numericUpDown_step";
            numericUpDown_step.Size = new Size(110, 26);
            numericUpDown_step.TabIndex = 37;
            numericUpDown_step.TextAlign = HorizontalAlignment.Right;
            // 
            // numericUpDown_target
            // 
            numericUpDown_target.Location = new Point(188, 28);
            numericUpDown_target.Margin = new Padding(5);
            numericUpDown_target.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown_target.Minimum = new decimal(new int[] { 100000000, 0, 0, int.MinValue });
            numericUpDown_target.Name = "numericUpDown_target";
            numericUpDown_target.Size = new Size(110, 26);
            numericUpDown_target.TabIndex = 26;
            numericUpDown_target.TextAlign = HorizontalAlignment.Right;
            // 
            // button_ccw
            // 
            button_ccw.Font = new Font("MS UI Gothic", 12F);
            button_ccw.Location = new Point(401, 28);
            button_ccw.Margin = new Padding(5);
            button_ccw.Name = "button_ccw";
            button_ccw.Size = new Size(77, 26);
            button_ccw.TabIndex = 31;
            button_ccw.Text = "CCW";
            button_ccw.UseVisualStyleBackColor = true;
            button_ccw.Click += ButtonCcw_Click;
            // 
            // button_abs
            // 
            button_abs.Font = new Font("MS UI Gothic", 12F);
            button_abs.Location = new Point(308, 28);
            button_abs.Margin = new Padding(5);
            button_abs.Name = "button_abs";
            button_abs.Size = new Size(77, 26);
            button_abs.TabIndex = 27;
            button_abs.Text = "ABS";
            button_abs.UseVisualStyleBackColor = true;
            button_abs.Click += ButtonAbs_Click;
            // 
            // button_stop
            // 
            button_stop.Font = new Font("MS UI Gothic", 12F, FontStyle.Regular, GraphicsUnit.Point, 128);
            button_stop.Location = new Point(877, 24);
            button_stop.Margin = new Padding(5);
            button_stop.Name = "button_stop";
            button_stop.Size = new Size(70, 43);
            button_stop.TabIndex = 45;
            button_stop.Text = "STOP";
            button_stop.UseVisualStyleBackColor = true;
            button_stop.Click += ButtonStop_Click;
            // 
            // radioButton_spdH
            // 
            radioButton_spdH.AutoSize = true;
            radioButton_spdH.Location = new Point(693, 27);
            radioButton_spdH.Name = "radioButton_spdH";
            radioButton_spdH.Size = new Size(43, 23);
            radioButton_spdH.TabIndex = 39;
            radioButton_spdH.TabStop = true;
            radioButton_spdH.Text = "Hi";
            radioButton_spdH.UseVisualStyleBackColor = true;
            // 
            // radioButton_spdM
            // 
            radioButton_spdM.AutoSize = true;
            radioButton_spdM.Location = new Point(742, 27);
            radioButton_spdM.Name = "radioButton_spdM";
            radioButton_spdM.Size = new Size(54, 23);
            radioButton_spdM.TabIndex = 40;
            radioButton_spdM.TabStop = true;
            radioButton_spdM.Text = "Mid";
            radioButton_spdM.UseVisualStyleBackColor = true;
            // 
            // radioButton_spdL
            // 
            radioButton_spdL.AutoSize = true;
            radioButton_spdL.Location = new Point(802, 27);
            radioButton_spdL.Name = "radioButton_spdL";
            radioButton_spdL.Size = new Size(47, 23);
            radioButton_spdL.TabIndex = 41;
            radioButton_spdL.TabStop = true;
            radioButton_spdL.Text = "Lo";
            radioButton_spdL.UseVisualStyleBackColor = true;
            // 
            // label_status
            // 
            label_status.AutoEllipsis = true;
            label_status.Font = new Font("MS UI Gothic", 11.25F, FontStyle.Regular, GraphicsUnit.Point, 128);
            label_status.ForeColor = Color.Firebrick;
            label_status.Location = new Point(250, 4);
            label_status.Name = "label_status";
            label_status.Size = new Size(610, 20);
            label_status.TabIndex = 46;
            label_status.Visible = false;
            // 
            // AxisControlParts
            // 
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Controls.Add(label_status);
            Controls.Add(button_stop);
            Controls.Add(groupBox_axis);
            Margin = new Padding(4, 4, 4, 0);
            Name = "AxisControlParts";
            Size = new Size(958, 79);
            groupBox_axis.ResumeLayout(false);
            groupBox_axis.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_step).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_target).EndInit();
            ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.GroupBox groupBox_axis;
        private System.Windows.Forms.Button button_cw;
        private System.Windows.Forms.TextBox textBox_value;
        private System.Windows.Forms.NumericUpDown numericUpDown_step;
        private System.Windows.Forms.NumericUpDown numericUpDown_target;
        private System.Windows.Forms.Button button_ccw;
        private System.Windows.Forms.Button button_abs;
        private System.Windows.Forms.Button button_stop;
        private Label label_unit;
        private RadioButton radioButton_spdL;
        private RadioButton radioButton_spdM;
        private RadioButton radioButton_spdH;
        private Label label_status;
    }
}
