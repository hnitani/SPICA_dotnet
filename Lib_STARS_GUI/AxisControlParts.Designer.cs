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
            groupBox1 = new GroupBox();
            label1 = new Label();
            button8 = new Button();
            textBox1 = new TextBox();
            numericUpDown6 = new NumericUpDown();
            numericUpDown8 = new NumericUpDown();
            button10 = new Button();
            button12 = new Button();
            button15 = new Button();
            radioButton_spdH = new RadioButton();
            radioButton_spdM = new RadioButton();
            radioButton_spdL = new RadioButton();
            groupBox1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown6).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown8).BeginInit();
            SuspendLayout();
            // 
            // groupBox1
            // 
            groupBox1.Controls.Add(radioButton_spdL);
            groupBox1.Controls.Add(radioButton_spdM);
            groupBox1.Controls.Add(radioButton_spdH);
            groupBox1.Controls.Add(label1);
            groupBox1.Controls.Add(button8);
            groupBox1.Controls.Add(textBox1);
            groupBox1.Controls.Add(numericUpDown6);
            groupBox1.Controls.Add(numericUpDown8);
            groupBox1.Controls.Add(button10);
            groupBox1.Controls.Add(button12);
            groupBox1.Font = new Font("MS UI Gothic", 14.25F, FontStyle.Regular, GraphicsUnit.Point, 128);
            groupBox1.Location = new Point(5, 5);
            groupBox1.Margin = new Padding(5);
            groupBox1.Name = "groupBox1";
            groupBox1.Padding = new Padding(5);
            groupBox1.Size = new Size(862, 66);
            groupBox1.TabIndex = 42;
            groupBox1.TabStop = false;
            groupBox1.Text = "AxisName";
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new Point(128, 31);
            label1.Name = "label1";
            label1.Size = new Size(55, 19);
            label1.TabIndex = 38;
            label1.Text = "label1";
            // 
            // button8
            // 
            button8.Font = new Font("MS UI Gothic", 12F);
            button8.Location = new Point(608, 27);
            button8.Margin = new Padding(5);
            button8.Name = "button8";
            button8.Size = new Size(77, 26);
            button8.TabIndex = 34;
            button8.Text = "CW";
            button8.UseVisualStyleBackColor = true;
            button8.Click += Button8_Click;
            // 
            // textBox1
            // 
            textBox1.Font = new Font("MS UI Gothic", 14.25F, FontStyle.Bold, GraphicsUnit.Point, 128);
            textBox1.Location = new Point(11, 28);
            textBox1.Margin = new Padding(5);
            textBox1.Name = "textBox1";
            textBox1.ReadOnly = true;
            textBox1.Size = new Size(109, 26);
            textBox1.TabIndex = 2;
            textBox1.TabStop = false;
            textBox1.TextAlign = HorizontalAlignment.Right;
            // 
            // numericUpDown6
            // 
            numericUpDown6.Location = new Point(488, 28);
            numericUpDown6.Margin = new Padding(5);
            numericUpDown6.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown6.Name = "numericUpDown6";
            numericUpDown6.Size = new Size(110, 26);
            numericUpDown6.TabIndex = 37;
            numericUpDown6.TextAlign = HorizontalAlignment.Right;
            // 
            // numericUpDown8
            // 
            numericUpDown8.Location = new Point(188, 28);
            numericUpDown8.Margin = new Padding(5);
            numericUpDown8.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown8.Minimum = new decimal(new int[] { 100000000, 0, 0, int.MinValue });
            numericUpDown8.Name = "numericUpDown8";
            numericUpDown8.Size = new Size(110, 26);
            numericUpDown8.TabIndex = 26;
            numericUpDown8.TextAlign = HorizontalAlignment.Right;
            // 
            // button10
            // 
            button10.Font = new Font("MS UI Gothic", 12F);
            button10.Location = new Point(401, 28);
            button10.Margin = new Padding(5);
            button10.Name = "button10";
            button10.Size = new Size(77, 26);
            button10.TabIndex = 31;
            button10.Text = "CCW";
            button10.UseVisualStyleBackColor = true;
            button10.Click += Button10_Click;
            // 
            // button12
            // 
            button12.Font = new Font("MS UI Gothic", 12F);
            button12.Location = new Point(308, 28);
            button12.Margin = new Padding(5);
            button12.Name = "button12";
            button12.Size = new Size(77, 26);
            button12.TabIndex = 27;
            button12.Text = "ABS";
            button12.UseVisualStyleBackColor = true;
            button12.Click += Button12_Click;
            // 
            // button15
            // 
            button15.Font = new Font("MS UI Gothic", 12F, FontStyle.Regular, GraphicsUnit.Point, 128);
            button15.Location = new Point(877, 24);
            button15.Margin = new Padding(5);
            button15.Name = "button15";
            button15.Size = new Size(70, 43);
            button15.TabIndex = 45;
            button15.Text = "STOP";
            button15.UseVisualStyleBackColor = true;
            button15.Click += Button15_Click;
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
            // AxisControlParts
            // 
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Controls.Add(button15);
            Controls.Add(groupBox1);
            Margin = new Padding(4, 4, 4, 0);
            Name = "AxisControlParts";
            Size = new Size(958, 79);
            groupBox1.ResumeLayout(false);
            groupBox1.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown6).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown8).EndInit();
            ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.GroupBox groupBox1;
        private System.Windows.Forms.Button button8;
        private System.Windows.Forms.TextBox textBox1;
        private System.Windows.Forms.NumericUpDown numericUpDown6;
        private System.Windows.Forms.NumericUpDown numericUpDown8;
        private System.Windows.Forms.Button button10;
        private System.Windows.Forms.Button button12;
        private System.Windows.Forms.Button button15;
        private Label label1;
        private RadioButton radioButton_spdL;
        private RadioButton radioButton_spdM;
        private RadioButton radioButton_spdH;
    }
}
