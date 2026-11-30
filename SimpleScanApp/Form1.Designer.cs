namespace SimpleScanApp
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            textBox_server = new TextBox();
            groupBox_stars = new GroupBox();
            textBox_connstatus = new TextBox();
            label_node = new Label();
            label_keyword = new Label();
            label_port = new Label();
            label_address = new Label();
            button_connect = new Button();
            checkBox_usekeyword = new CheckBox();
            numericUpDown_port = new NumericUpDown();
            textBox_keyword = new TextBox();
            textBox_node = new TextBox();
            statusStrip_main = new StatusStrip();
            toolStripStatusLabel_message = new ToolStripStatusLabel();
            groupBox_devices = new GroupBox();
            textBox_axischild = new TextBox();
            radioButton_axischild_manual = new RadioButton();
            radioButton_axischild_list = new RadioButton();
            numericUpDown_decimals = new NumericUpDown();
            label_decimals = new Label();
            label_childnode = new Label();
            button_axisset = new Button();
            comboBox_axischild = new ComboBox();
            label_parentnode = new Label();
            button_counterset = new Button();
            label_counter = new Label();
            label_axis = new Label();
            comboBox_counter = new ComboBox();
            comboBox_axisparent = new ComboBox();
            button_refresh = new Button();
            groupBox_axis = new GroupBox();
            button_axisstop = new Button();
            button_cw = new Button();
            button_ccw = new Button();
            numericUpDown_rel = new NumericUpDown();
            button_moveabs = new Button();
            numericUpDown_abs = new NumericUpDown();
            textBox_axisbusy = new TextBox();
            textBox_pv = new TextBox();
            label_presentvalue = new Label();
            groupBox_counter = new GroupBox();
            label_offset = new Label();
            label_count = new Label();
            radioButton_net = new RadioButton();
            radioButton_gross = new RadioButton();
            textBox_offset2 = new TextBox();
            textBox_offset1 = new TextBox();
            textBox_pulse2 = new TextBox();
            comboBox_count2 = new ComboBox();
            textBox_pulse1 = new TextBox();
            comboBox_count1 = new ComboBox();
            textBox_counterbusy = new TextBox();
            button_countoffset = new Button();
            button_counterstop = new Button();
            button_count = new Button();
            numericUpDown_countdwell = new NumericUpDown();
            groupBox_scan = new GroupBox();
            label_scanstart = new Label();
            label_scanend = new Label();
            label_scanstep = new Label();
            label_scandwell = new Label();
            label_scanbacklash = new Label();
            label_scanchannel = new Label();
            numericUpDown_start = new NumericUpDown();
            numericUpDown_end = new NumericUpDown();
            numericUpDown_step = new NumericUpDown();
            numericUpDown_scandwell = new NumericUpDown();
            numericUpDown_backlash = new NumericUpDown();
            comboBox_scanch = new ComboBox();
            checkBox_net = new CheckBox();
            button_scan = new Button();
            button_scanstop = new Button();
            textBox_scanstatus = new TextBox();
            chart_scan = new System.Windows.Forms.DataVisualization.Charting.Chart();
            panel_chartbar = new Panel();
            button_savecsv = new Button();
            panel_right = new Panel();
            panel_left = new Panel();
            label1 = new Label();
            label2 = new Label();
            groupBox_stars.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_port).BeginInit();
            statusStrip_main.SuspendLayout();
            groupBox_devices.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_decimals).BeginInit();
            groupBox_axis.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_rel).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_abs).BeginInit();
            groupBox_counter.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_countdwell).BeginInit();
            groupBox_scan.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_start).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_end).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_step).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_scandwell).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_backlash).BeginInit();
            ((System.ComponentModel.ISupportInitialize)chart_scan).BeginInit();
            panel_chartbar.SuspendLayout();
            panel_right.SuspendLayout();
            panel_left.SuspendLayout();
            SuspendLayout();
            // 
            // textBox_server
            // 
            textBox_server.Location = new Point(17, 45);
            textBox_server.Name = "textBox_server";
            textBox_server.Size = new Size(100, 23);
            textBox_server.TabIndex = 0;
            textBox_server.Text = "xafs-src.kek.jp";
            // 
            // groupBox_stars
            // 
            groupBox_stars.Controls.Add(textBox_connstatus);
            groupBox_stars.Controls.Add(label_node);
            groupBox_stars.Controls.Add(label_keyword);
            groupBox_stars.Controls.Add(label_port);
            groupBox_stars.Controls.Add(label_address);
            groupBox_stars.Controls.Add(button_connect);
            groupBox_stars.Controls.Add(checkBox_usekeyword);
            groupBox_stars.Controls.Add(numericUpDown_port);
            groupBox_stars.Controls.Add(textBox_keyword);
            groupBox_stars.Controls.Add(textBox_node);
            groupBox_stars.Controls.Add(textBox_server);
            groupBox_stars.Location = new Point(12, 12);
            groupBox_stars.Name = "groupBox_stars";
            groupBox_stars.Size = new Size(526, 110);
            groupBox_stars.TabIndex = 1;
            groupBox_stars.TabStop = false;
            groupBox_stars.Text = "STARS Connection";
            // 
            // textBox_connstatus
            // 
            textBox_connstatus.Location = new Point(410, 77);
            textBox_connstatus.Name = "textBox_connstatus";
            textBox_connstatus.ReadOnly = true;
            textBox_connstatus.Size = new Size(100, 23);
            textBox_connstatus.TabIndex = 12;
            textBox_connstatus.Text = "Not connected";
            textBox_connstatus.TextAlign = HorizontalAlignment.Center;
            // 
            // label_node
            // 
            label_node.AutoSize = true;
            label_node.Location = new Point(207, 27);
            label_node.Name = "label_node";
            label_node.Size = new Size(36, 15);
            label_node.TabIndex = 11;
            label_node.Text = "Node";
            // 
            // label_keyword
            // 
            label_keyword.AutoSize = true;
            label_keyword.Location = new Point(313, 27);
            label_keyword.Name = "label_keyword";
            label_keyword.Size = new Size(98, 15);
            label_keyword.TabIndex = 10;
            label_keyword.Text = "Keyword / Keyfile";
            // 
            // label_port
            // 
            label_port.AutoSize = true;
            label_port.Location = new Point(123, 27);
            label_port.Name = "label_port";
            label_port.Size = new Size(29, 15);
            label_port.TabIndex = 8;
            label_port.Text = "Port";
            // 
            // label_address
            // 
            label_address.AutoSize = true;
            label_address.Location = new Point(17, 27);
            label_address.Name = "label_address";
            label_address.Size = new Size(49, 15);
            label_address.TabIndex = 7;
            label_address.Text = "Address";
            // 
            // button_connect
            // 
            button_connect.Location = new Point(329, 76);
            button_connect.Name = "button_connect";
            button_connect.Size = new Size(75, 23);
            button_connect.TabIndex = 6;
            button_connect.Text = "Connect";
            button_connect.UseVisualStyleBackColor = true;
            button_connect.Click += button_connect_Click;
            // 
            // checkBox_usekeyword
            // 
            checkBox_usekeyword.AutoSize = true;
            checkBox_usekeyword.Checked = true;
            checkBox_usekeyword.CheckState = CheckState.Checked;
            checkBox_usekeyword.Location = new Point(419, 49);
            checkBox_usekeyword.Name = "checkBox_usekeyword";
            checkBox_usekeyword.Size = new Size(91, 19);
            checkBox_usekeyword.TabIndex = 5;
            checkBox_usekeyword.Text = "UseKeyword";
            checkBox_usekeyword.UseVisualStyleBackColor = true;
            // 
            // numericUpDown_port
            // 
            numericUpDown_port.Location = new Point(123, 45);
            numericUpDown_port.Maximum = new decimal(new int[] { 65535, 0, 0, 0 });
            numericUpDown_port.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            numericUpDown_port.Name = "numericUpDown_port";
            numericUpDown_port.Size = new Size(78, 23);
            numericUpDown_port.TabIndex = 4;
            numericUpDown_port.TextAlign = HorizontalAlignment.Right;
            numericUpDown_port.Value = new decimal(new int[] { 6057, 0, 0, 0 });
            // 
            // textBox_keyword
            // 
            textBox_keyword.Location = new Point(313, 45);
            textBox_keyword.Name = "textBox_keyword";
            textBox_keyword.Size = new Size(100, 23);
            textBox_keyword.TabIndex = 3;
            textBox_keyword.Text = "stars";
            textBox_keyword.DoubleClick += textBox_keyword_DoubleClick;
            // 
            // textBox_node
            // 
            textBox_node.Location = new Point(207, 45);
            textBox_node.Name = "textBox_node";
            textBox_node.Size = new Size(100, 23);
            textBox_node.TabIndex = 2;
            textBox_node.Text = "term1";
            // 
            // statusStrip_main
            // 
            statusStrip_main.Items.AddRange(new ToolStripItem[] { toolStripStatusLabel_message });
            statusStrip_main.Location = new Point(0, 558);
            statusStrip_main.Name = "statusStrip_main";
            statusStrip_main.Size = new Size(1166, 22);
            statusStrip_main.TabIndex = 2;
            statusStrip_main.Text = "statusStrip_main";
            // 
            // toolStripStatusLabel_message
            // 
            toolStripStatusLabel_message.Name = "toolStripStatusLabel_message";
            toolStripStatusLabel_message.Size = new Size(1217, 17);
            toolStripStatusLabel_message.Spring = true;
            toolStripStatusLabel_message.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // groupBox_devices
            // 
            groupBox_devices.Controls.Add(textBox_axischild);
            groupBox_devices.Controls.Add(radioButton_axischild_manual);
            groupBox_devices.Controls.Add(radioButton_axischild_list);
            groupBox_devices.Controls.Add(numericUpDown_decimals);
            groupBox_devices.Controls.Add(label_decimals);
            groupBox_devices.Controls.Add(label_childnode);
            groupBox_devices.Controls.Add(button_axisset);
            groupBox_devices.Controls.Add(comboBox_axischild);
            groupBox_devices.Controls.Add(label_parentnode);
            groupBox_devices.Controls.Add(button_counterset);
            groupBox_devices.Controls.Add(label_counter);
            groupBox_devices.Controls.Add(label_axis);
            groupBox_devices.Controls.Add(comboBox_counter);
            groupBox_devices.Controls.Add(comboBox_axisparent);
            groupBox_devices.Controls.Add(button_refresh);
            groupBox_devices.Location = new Point(12, 128);
            groupBox_devices.Name = "groupBox_devices";
            groupBox_devices.Size = new Size(526, 175);
            groupBox_devices.TabIndex = 3;
            groupBox_devices.TabStop = false;
            groupBox_devices.Text = "Device Select";
            // 
            // textBox_axischild
            // 
            textBox_axischild.Location = new Point(206, 98);
            textBox_axischild.Name = "textBox_axischild";
            textBox_axischild.Size = new Size(121, 23);
            textBox_axischild.TabIndex = 24;
            // 
            // radioButton_axischild_manual
            // 
            radioButton_axischild_manual.AutoSize = true;
            radioButton_axischild_manual.Location = new Point(59, 102);
            radioButton_axischild_manual.Name = "radioButton_axischild_manual";
            radioButton_axischild_manual.Size = new Size(131, 19);
            radioButton_axischild_manual.TabIndex = 23;
            radioButton_axischild_manual.Text = "Child Node Input ->";
            radioButton_axischild_manual.UseVisualStyleBackColor = true;
            // 
            // radioButton_axischild_list
            // 
            radioButton_axischild_list.AutoSize = true;
            radioButton_axischild_list.Checked = true;
            radioButton_axischild_list.Location = new Point(59, 72);
            radioButton_axischild_list.Name = "radioButton_axischild_list";
            radioButton_axischild_list.Size = new Size(14, 13);
            radioButton_axischild_list.TabIndex = 22;
            radioButton_axischild_list.TabStop = true;
            radioButton_axischild_list.UseVisualStyleBackColor = true;
            // 
            // numericUpDown_decimals
            // 
            numericUpDown_decimals.Location = new Point(414, 66);
            numericUpDown_decimals.Name = "numericUpDown_decimals";
            numericUpDown_decimals.Size = new Size(48, 23);
            numericUpDown_decimals.TabIndex = 21;
            numericUpDown_decimals.TextAlign = HorizontalAlignment.Center;
            numericUpDown_decimals.Value = new decimal(new int[] { 3, 0, 0, 0 });
            // 
            // label_decimals
            // 
            label_decimals.AutoSize = true;
            label_decimals.Location = new Point(414, 49);
            label_decimals.Name = "label_decimals";
            label_decimals.Size = new Size(85, 15);
            label_decimals.TabIndex = 20;
            label_decimals.Text = "Decimal places";
            // 
            // label_childnode
            // 
            label_childnode.AutoSize = true;
            label_childnode.Location = new Point(206, 49);
            label_childnode.Name = "label_childnode";
            label_childnode.Size = new Size(66, 15);
            label_childnode.TabIndex = 19;
            label_childnode.Text = "Child Node";
            // 
            // button_axisset
            // 
            button_axisset.Location = new Point(333, 66);
            button_axisset.Name = "button_axisset";
            button_axisset.Size = new Size(75, 23);
            button_axisset.TabIndex = 18;
            button_axisset.Text = "Set";
            button_axisset.UseVisualStyleBackColor = true;
            button_axisset.Click += button_axisset_Click;
            // 
            // comboBox_axischild
            // 
            comboBox_axischild.FormattingEnabled = true;
            comboBox_axischild.Location = new Point(206, 66);
            comboBox_axischild.Name = "comboBox_axischild";
            comboBox_axischild.Size = new Size(121, 23);
            comboBox_axischild.TabIndex = 17;
            // 
            // label_parentnode
            // 
            label_parentnode.AutoSize = true;
            label_parentnode.Location = new Point(79, 49);
            label_parentnode.Name = "label_parentnode";
            label_parentnode.Size = new Size(73, 15);
            label_parentnode.TabIndex = 16;
            label_parentnode.Text = "Parent Node";
            // 
            // button_counterset
            // 
            button_counterset.Location = new Point(206, 135);
            button_counterset.Name = "button_counterset";
            button_counterset.Size = new Size(75, 23);
            button_counterset.TabIndex = 15;
            button_counterset.Text = "Select";
            button_counterset.UseVisualStyleBackColor = true;
            button_counterset.Click += button_counterset_Click;
            // 
            // label_counter
            // 
            label_counter.AutoSize = true;
            label_counter.Location = new Point(24, 139);
            label_counter.Name = "label_counter";
            label_counter.Size = new Size(49, 15);
            label_counter.TabIndex = 10;
            label_counter.Text = "Counter";
            // 
            // label_axis
            // 
            label_axis.AutoSize = true;
            label_axis.Location = new Point(24, 71);
            label_axis.Name = "label_axis";
            label_axis.Size = new Size(29, 15);
            label_axis.TabIndex = 9;
            label_axis.Text = "Axis";
            // 
            // comboBox_counter
            // 
            comboBox_counter.FormattingEnabled = true;
            comboBox_counter.Location = new Point(79, 136);
            comboBox_counter.Name = "comboBox_counter";
            comboBox_counter.Size = new Size(121, 23);
            comboBox_counter.TabIndex = 2;
            // 
            // comboBox_axisparent
            // 
            comboBox_axisparent.FormattingEnabled = true;
            comboBox_axisparent.Location = new Point(79, 67);
            comboBox_axisparent.Name = "comboBox_axisparent";
            comboBox_axisparent.Size = new Size(121, 23);
            comboBox_axisparent.TabIndex = 1;
            comboBox_axisparent.SelectedIndexChanged += comboBox_axisparent_SelectedIndexChanged;
            // 
            // button_refresh
            // 
            button_refresh.Location = new Point(17, 22);
            button_refresh.Name = "button_refresh";
            button_refresh.Size = new Size(75, 23);
            button_refresh.TabIndex = 0;
            button_refresh.Text = "Refresh";
            button_refresh.UseVisualStyleBackColor = true;
            button_refresh.Click += button_refresh_Click;
            // 
            // groupBox_axis
            // 
            groupBox_axis.Controls.Add(button_axisstop);
            groupBox_axis.Controls.Add(button_cw);
            groupBox_axis.Controls.Add(button_ccw);
            groupBox_axis.Controls.Add(numericUpDown_rel);
            groupBox_axis.Controls.Add(button_moveabs);
            groupBox_axis.Controls.Add(numericUpDown_abs);
            groupBox_axis.Controls.Add(textBox_axisbusy);
            groupBox_axis.Controls.Add(textBox_pv);
            groupBox_axis.Controls.Add(label_presentvalue);
            groupBox_axis.Location = new Point(12, 309);
            groupBox_axis.Name = "groupBox_axis";
            groupBox_axis.Size = new Size(526, 94);
            groupBox_axis.TabIndex = 4;
            groupBox_axis.TabStop = false;
            groupBox_axis.Text = "Axis Control";
            // 
            // button_axisstop
            // 
            button_axisstop.Location = new Point(424, 60);
            button_axisstop.Name = "button_axisstop";
            button_axisstop.Size = new Size(75, 23);
            button_axisstop.TabIndex = 20;
            button_axisstop.Text = "Stop";
            button_axisstop.UseVisualStyleBackColor = true;
            button_axisstop.Click += button_axisstop_Click;
            // 
            // button_cw
            // 
            button_cw.Location = new Point(358, 60);
            button_cw.Name = "button_cw";
            button_cw.Size = new Size(47, 23);
            button_cw.TabIndex = 19;
            button_cw.Text = "CW";
            button_cw.UseVisualStyleBackColor = true;
            button_cw.Click += button_cw_Click;
            // 
            // button_ccw
            // 
            button_ccw.Location = new Point(198, 60);
            button_ccw.Name = "button_ccw";
            button_ccw.Size = new Size(47, 23);
            button_ccw.TabIndex = 18;
            button_ccw.Text = "CCW";
            button_ccw.UseVisualStyleBackColor = true;
            button_ccw.Click += button_ccw_Click;
            // 
            // numericUpDown_rel
            // 
            numericUpDown_rel.Location = new Point(251, 60);
            numericUpDown_rel.Maximum = new decimal(new int[] { 10000000, 0, 0, 0 });
            numericUpDown_rel.Name = "numericUpDown_rel";
            numericUpDown_rel.Size = new Size(101, 23);
            numericUpDown_rel.TabIndex = 17;
            numericUpDown_rel.TextAlign = HorizontalAlignment.Right;
            // 
            // button_moveabs
            // 
            button_moveabs.Location = new Point(135, 60);
            button_moveabs.Name = "button_moveabs";
            button_moveabs.Size = new Size(47, 23);
            button_moveabs.TabIndex = 16;
            button_moveabs.Text = "ABS";
            button_moveabs.UseVisualStyleBackColor = true;
            button_moveabs.Click += button_moveabs_Click;
            // 
            // numericUpDown_abs
            // 
            numericUpDown_abs.Location = new Point(28, 60);
            numericUpDown_abs.Maximum = new decimal(new int[] { 10000000, 0, 0, 0 });
            numericUpDown_abs.Minimum = new decimal(new int[] { 10000000, 0, 0, int.MinValue });
            numericUpDown_abs.Name = "numericUpDown_abs";
            numericUpDown_abs.Size = new Size(101, 23);
            numericUpDown_abs.TabIndex = 15;
            numericUpDown_abs.TextAlign = HorizontalAlignment.Right;
            // 
            // textBox_axisbusy
            // 
            textBox_axisbusy.Location = new Point(435, 26);
            textBox_axisbusy.Name = "textBox_axisbusy";
            textBox_axisbusy.ReadOnly = true;
            textBox_axisbusy.Size = new Size(58, 23);
            textBox_axisbusy.TabIndex = 14;
            textBox_axisbusy.TextAlign = HorizontalAlignment.Center;
            // 
            // textBox_pv
            // 
            textBox_pv.Location = new Point(89, 31);
            textBox_pv.Name = "textBox_pv";
            textBox_pv.ReadOnly = true;
            textBox_pv.Size = new Size(91, 23);
            textBox_pv.TabIndex = 13;
            textBox_pv.TextAlign = HorizontalAlignment.Right;
            // 
            // label_presentvalue
            // 
            label_presentvalue.AutoSize = true;
            label_presentvalue.Location = new Point(6, 34);
            label_presentvalue.Name = "label_presentvalue";
            label_presentvalue.Size = new Size(77, 15);
            label_presentvalue.TabIndex = 10;
            label_presentvalue.Text = "Present Value";
            // 
            // groupBox_counter
            // 
            groupBox_counter.Controls.Add(label1);
            groupBox_counter.Controls.Add(label2);
            groupBox_counter.Controls.Add(label_offset);
            groupBox_counter.Controls.Add(label_count);
            groupBox_counter.Controls.Add(radioButton_net);
            groupBox_counter.Controls.Add(radioButton_gross);
            groupBox_counter.Controls.Add(textBox_offset2);
            groupBox_counter.Controls.Add(textBox_offset1);
            groupBox_counter.Controls.Add(textBox_pulse2);
            groupBox_counter.Controls.Add(comboBox_count2);
            groupBox_counter.Controls.Add(textBox_pulse1);
            groupBox_counter.Controls.Add(comboBox_count1);
            groupBox_counter.Controls.Add(textBox_counterbusy);
            groupBox_counter.Controls.Add(button_countoffset);
            groupBox_counter.Controls.Add(button_counterstop);
            groupBox_counter.Controls.Add(button_count);
            groupBox_counter.Controls.Add(numericUpDown_countdwell);
            groupBox_counter.Location = new Point(12, 409);
            groupBox_counter.Name = "groupBox_counter";
            groupBox_counter.Size = new Size(526, 141);
            groupBox_counter.TabIndex = 5;
            groupBox_counter.TabStop = false;
            groupBox_counter.Text = "Counter Control";
            // 
            // label_offset
            // 
            label_offset.AutoSize = true;
            label_offset.Location = new Point(170, 63);
            label_offset.Name = "label_offset";
            label_offset.Size = new Size(63, 15);
            label_offset.TabIndex = 30;
            label_offset.Text = "Offset /sec";
            // 
            // label_count
            // 
            label_count.AutoSize = true;
            label_count.Location = new Point(90, 63);
            label_count.Name = "label_count";
            label_count.Size = new Size(39, 15);
            label_count.TabIndex = 29;
            label_count.Text = "Count";
            // 
            // radioButton_net
            // 
            radioButton_net.AutoSize = true;
            radioButton_net.Checked = true;
            radioButton_net.Location = new Point(447, 110);
            radioButton_net.Name = "radioButton_net";
            radioButton_net.Size = new Size(44, 19);
            radioButton_net.TabIndex = 28;
            radioButton_net.TabStop = true;
            radioButton_net.Text = "Net";
            radioButton_net.UseVisualStyleBackColor = true;
            // 
            // radioButton_gross
            // 
            radioButton_gross.AutoSize = true;
            radioButton_gross.Location = new Point(387, 110);
            radioButton_gross.Name = "radioButton_gross";
            radioButton_gross.Size = new Size(54, 19);
            radioButton_gross.TabIndex = 27;
            radioButton_gross.Text = "Gross";
            radioButton_gross.UseVisualStyleBackColor = true;
            // 
            // textBox_offset2
            // 
            textBox_offset2.Location = new Point(419, 79);
            textBox_offset2.Name = "textBox_offset2";
            textBox_offset2.ReadOnly = true;
            textBox_offset2.Size = new Size(74, 23);
            textBox_offset2.TabIndex = 26;
            textBox_offset2.TextAlign = HorizontalAlignment.Center;
            // 
            // textBox_offset1
            // 
            textBox_offset1.Location = new Point(170, 80);
            textBox_offset1.Name = "textBox_offset1";
            textBox_offset1.ReadOnly = true;
            textBox_offset1.Size = new Size(74, 23);
            textBox_offset1.TabIndex = 25;
            textBox_offset1.TextAlign = HorizontalAlignment.Center;
            // 
            // textBox_pulse2
            // 
            textBox_pulse2.Location = new Point(339, 80);
            textBox_pulse2.Name = "textBox_pulse2";
            textBox_pulse2.ReadOnly = true;
            textBox_pulse2.Size = new Size(74, 23);
            textBox_pulse2.TabIndex = 24;
            textBox_pulse2.TextAlign = HorizontalAlignment.Center;
            // 
            // comboBox_count2
            // 
            comboBox_count2.FormattingEnabled = true;
            comboBox_count2.Location = new Point(266, 80);
            comboBox_count2.Name = "comboBox_count2";
            comboBox_count2.Size = new Size(62, 23);
            comboBox_count2.TabIndex = 23;
            comboBox_count2.SelectedIndexChanged += comboBox_count1_SelectedIndexChanged;
            // 
            // textBox_pulse1
            // 
            textBox_pulse1.Location = new Point(90, 81);
            textBox_pulse1.Name = "textBox_pulse1";
            textBox_pulse1.ReadOnly = true;
            textBox_pulse1.Size = new Size(74, 23);
            textBox_pulse1.TabIndex = 22;
            textBox_pulse1.TextAlign = HorizontalAlignment.Center;
            // 
            // comboBox_count1
            // 
            comboBox_count1.FormattingEnabled = true;
            comboBox_count1.Location = new Point(17, 81);
            comboBox_count1.Name = "comboBox_count1";
            comboBox_count1.Size = new Size(62, 23);
            comboBox_count1.TabIndex = 21;
            comboBox_count1.SelectedIndexChanged += comboBox_count1_SelectedIndexChanged;
            // 
            // textBox_counterbusy
            // 
            textBox_counterbusy.Location = new Point(435, 31);
            textBox_counterbusy.Name = "textBox_counterbusy";
            textBox_counterbusy.ReadOnly = true;
            textBox_counterbusy.Size = new Size(58, 23);
            textBox_counterbusy.TabIndex = 20;
            textBox_counterbusy.TextAlign = HorizontalAlignment.Center;
            // 
            // button_countoffset
            // 
            button_countoffset.Location = new Point(170, 32);
            button_countoffset.Name = "button_countoffset";
            button_countoffset.Size = new Size(89, 23);
            button_countoffset.TabIndex = 19;
            button_countoffset.Text = "Offset count";
            button_countoffset.UseVisualStyleBackColor = true;
            button_countoffset.Click += button_countoffset_Click;
            // 
            // button_counterstop
            // 
            button_counterstop.Location = new Point(277, 32);
            button_counterstop.Name = "button_counterstop";
            button_counterstop.Size = new Size(75, 23);
            button_counterstop.TabIndex = 18;
            button_counterstop.Text = "Stop";
            button_counterstop.UseVisualStyleBackColor = true;
            button_counterstop.Click += button_counterstop_Click;
            // 
            // button_count
            // 
            button_count.Location = new Point(89, 32);
            button_count.Name = "button_count";
            button_count.Size = new Size(75, 23);
            button_count.TabIndex = 17;
            button_count.Text = "Count";
            button_count.UseVisualStyleBackColor = true;
            button_count.Click += button_count_Click;
            // 
            // numericUpDown_countdwell
            // 
            numericUpDown_countdwell.DecimalPlaces = 2;
            numericUpDown_countdwell.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            numericUpDown_countdwell.Location = new Point(17, 32);
            numericUpDown_countdwell.Maximum = new decimal(new int[] { 10000000, 0, 0, 0 });
            numericUpDown_countdwell.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            numericUpDown_countdwell.Name = "numericUpDown_countdwell";
            numericUpDown_countdwell.Size = new Size(62, 23);
            numericUpDown_countdwell.TabIndex = 16;
            numericUpDown_countdwell.TextAlign = HorizontalAlignment.Right;
            numericUpDown_countdwell.Value = new decimal(new int[] { 1, 0, 0, 0 });
            // 
            // groupBox_scan
            // 
            groupBox_scan.Controls.Add(label_scanstart);
            groupBox_scan.Controls.Add(label_scanend);
            groupBox_scan.Controls.Add(label_scanstep);
            groupBox_scan.Controls.Add(label_scandwell);
            groupBox_scan.Controls.Add(label_scanbacklash);
            groupBox_scan.Controls.Add(label_scanchannel);
            groupBox_scan.Controls.Add(numericUpDown_start);
            groupBox_scan.Controls.Add(numericUpDown_end);
            groupBox_scan.Controls.Add(numericUpDown_step);
            groupBox_scan.Controls.Add(numericUpDown_scandwell);
            groupBox_scan.Controls.Add(numericUpDown_backlash);
            groupBox_scan.Controls.Add(comboBox_scanch);
            groupBox_scan.Controls.Add(checkBox_net);
            groupBox_scan.Controls.Add(button_scan);
            groupBox_scan.Controls.Add(button_scanstop);
            groupBox_scan.Controls.Add(textBox_scanstatus);
            groupBox_scan.Dock = DockStyle.Top;
            groupBox_scan.Location = new Point(8, 12);
            groupBox_scan.Name = "groupBox_scan";
            groupBox_scan.Size = new Size(592, 118);
            groupBox_scan.TabIndex = 5;
            groupBox_scan.TabStop = false;
            groupBox_scan.Text = "1-Axis Scan";
            // 
            // label_scanstart
            // 
            label_scanstart.AutoSize = true;
            label_scanstart.Location = new Point(15, 27);
            label_scanstart.Name = "label_scanstart";
            label_scanstart.Size = new Size(31, 15);
            label_scanstart.TabIndex = 0;
            label_scanstart.Text = "Start";
            // 
            // label_scanend
            // 
            label_scanend.AutoSize = true;
            label_scanend.Location = new Point(135, 27);
            label_scanend.Name = "label_scanend";
            label_scanend.Size = new Size(27, 15);
            label_scanend.TabIndex = 1;
            label_scanend.Text = "End";
            // 
            // label_scanstep
            // 
            label_scanstep.AutoSize = true;
            label_scanstep.Location = new Point(255, 27);
            label_scanstep.Name = "label_scanstep";
            label_scanstep.Size = new Size(30, 15);
            label_scanstep.TabIndex = 2;
            label_scanstep.Text = "Step";
            // 
            // label_scandwell
            // 
            label_scandwell.AutoSize = true;
            label_scandwell.Location = new Point(375, 27);
            label_scandwell.Name = "label_scandwell";
            label_scandwell.Size = new Size(52, 15);
            label_scandwell.TabIndex = 3;
            label_scandwell.Text = "Dwell (s)";
            // 
            // label_scanbacklash
            // 
            label_scanbacklash.AutoSize = true;
            label_scanbacklash.Location = new Point(481, 27);
            label_scanbacklash.Name = "label_scanbacklash";
            label_scanbacklash.Size = new Size(91, 15);
            label_scanbacklash.TabIndex = 4;
            label_scanbacklash.Text = "Backlash (steps)";
            // 
            // label_scanchannel
            // 
            label_scanchannel.AutoSize = true;
            label_scanchannel.Location = new Point(25, 85);
            label_scanchannel.Name = "label_scanchannel";
            label_scanchannel.Size = new Size(68, 15);
            label_scanchannel.TabIndex = 5;
            label_scanchannel.Text = "Counter ch.";
            // 
            // numericUpDown_start
            // 
            numericUpDown_start.DecimalPlaces = 3;
            numericUpDown_start.Location = new Point(15, 45);
            numericUpDown_start.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown_start.Minimum = new decimal(new int[] { 100000000, 0, 0, int.MinValue });
            numericUpDown_start.Name = "numericUpDown_start";
            numericUpDown_start.Size = new Size(100, 23);
            numericUpDown_start.TabIndex = 0;
            numericUpDown_start.TextAlign = HorizontalAlignment.Right;
            // 
            // numericUpDown_end
            // 
            numericUpDown_end.DecimalPlaces = 3;
            numericUpDown_end.Location = new Point(135, 45);
            numericUpDown_end.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown_end.Minimum = new decimal(new int[] { 100000000, 0, 0, int.MinValue });
            numericUpDown_end.Name = "numericUpDown_end";
            numericUpDown_end.Size = new Size(100, 23);
            numericUpDown_end.TabIndex = 1;
            numericUpDown_end.TextAlign = HorizontalAlignment.Right;
            numericUpDown_end.Value = new decimal(new int[] { 10, 0, 0, 0 });
            // 
            // numericUpDown_step
            // 
            numericUpDown_step.DecimalPlaces = 3;
            numericUpDown_step.Location = new Point(255, 45);
            numericUpDown_step.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numericUpDown_step.Minimum = new decimal(new int[] { 100000000, 0, 0, int.MinValue });
            numericUpDown_step.Name = "numericUpDown_step";
            numericUpDown_step.Size = new Size(100, 23);
            numericUpDown_step.TabIndex = 2;
            numericUpDown_step.TextAlign = HorizontalAlignment.Right;
            numericUpDown_step.Value = new decimal(new int[] { 1, 0, 0, 0 });
            // 
            // numericUpDown_scandwell
            // 
            numericUpDown_scandwell.DecimalPlaces = 2;
            numericUpDown_scandwell.Location = new Point(375, 45);
            numericUpDown_scandwell.Maximum = new decimal(new int[] { 10000000, 0, 0, 0 });
            numericUpDown_scandwell.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            numericUpDown_scandwell.Name = "numericUpDown_scandwell";
            numericUpDown_scandwell.Size = new Size(90, 23);
            numericUpDown_scandwell.TabIndex = 3;
            numericUpDown_scandwell.TextAlign = HorizontalAlignment.Right;
            numericUpDown_scandwell.Value = new decimal(new int[] { 1, 0, 0, 0 });
            // 
            // numericUpDown_backlash
            // 
            numericUpDown_backlash.Location = new Point(481, 45);
            numericUpDown_backlash.Name = "numericUpDown_backlash";
            numericUpDown_backlash.Size = new Size(100, 23);
            numericUpDown_backlash.TabIndex = 4;
            numericUpDown_backlash.TextAlign = HorizontalAlignment.Right;
            // 
            // comboBox_scanch
            // 
            comboBox_scanch.DropDownStyle = ComboBoxStyle.DropDownList;
            comboBox_scanch.Location = new Point(99, 82);
            comboBox_scanch.Name = "comboBox_scanch";
            comboBox_scanch.Size = new Size(80, 23);
            comboBox_scanch.TabIndex = 5;
            // 
            // checkBox_net
            // 
            checkBox_net.AutoSize = true;
            checkBox_net.Location = new Point(185, 84);
            checkBox_net.Name = "checkBox_net";
            checkBox_net.Size = new Size(79, 19);
            checkBox_net.TabIndex = 6;
            checkBox_net.Text = "Net count";
            checkBox_net.UseVisualStyleBackColor = true;
            // 
            // button_scan
            // 
            button_scan.Location = new Point(289, 80);
            button_scan.Name = "button_scan";
            button_scan.Size = new Size(75, 25);
            button_scan.TabIndex = 7;
            button_scan.Text = "Scan";
            button_scan.UseVisualStyleBackColor = true;
            button_scan.Click += button_scan_Click;
            // 
            // button_scanstop
            // 
            button_scanstop.Enabled = false;
            button_scanstop.Location = new Point(506, 82);
            button_scanstop.Name = "button_scanstop";
            button_scanstop.Size = new Size(75, 25);
            button_scanstop.TabIndex = 9;
            button_scanstop.Text = "Stop";
            button_scanstop.UseVisualStyleBackColor = true;
            button_scanstop.Click += button_scanstop_Click;
            // 
            // textBox_scanstatus
            // 
            textBox_scanstatus.Location = new Point(370, 84);
            textBox_scanstatus.Name = "textBox_scanstatus";
            textBox_scanstatus.ReadOnly = true;
            textBox_scanstatus.Size = new Size(95, 23);
            textBox_scanstatus.TabIndex = 8;
            // 
            // chart_scan
            // 
            chart_scan.Dock = DockStyle.Fill;
            chart_scan.Location = new Point(8, 130);
            chart_scan.Name = "chart_scan";
            chart_scan.Size = new Size(592, 394);
            chart_scan.TabIndex = 6;
            // 
            // panel_chartbar
            // 
            panel_chartbar.Controls.Add(button_savecsv);
            panel_chartbar.Dock = DockStyle.Bottom;
            panel_chartbar.Location = new Point(8, 524);
            panel_chartbar.Name = "panel_chartbar";
            panel_chartbar.Size = new Size(592, 34);
            panel_chartbar.TabIndex = 7;
            // 
            // button_savecsv
            // 
            button_savecsv.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            button_savecsv.Location = new Point(497, 4);
            button_savecsv.Name = "button_savecsv";
            button_savecsv.Size = new Size(90, 26);
            button_savecsv.TabIndex = 0;
            button_savecsv.Text = "Save CSV...";
            button_savecsv.UseVisualStyleBackColor = true;
            button_savecsv.Click += button_savecsv_Click;
            // 
            // panel_right
            // 
            panel_right.Controls.Add(chart_scan);
            panel_right.Controls.Add(panel_chartbar);
            panel_right.Controls.Add(groupBox_scan);
            panel_right.Dock = DockStyle.Fill;
            panel_right.Location = new Point(554, 0);
            panel_right.Name = "panel_right";
            panel_right.Padding = new Padding(8, 12, 12, 0);
            panel_right.Size = new Size(612, 558);
            panel_right.TabIndex = 4;
            // 
            // panel_left
            // 
            panel_left.Controls.Add(groupBox_counter);
            panel_left.Controls.Add(groupBox_axis);
            panel_left.Controls.Add(groupBox_devices);
            panel_left.Controls.Add(groupBox_stars);
            panel_left.Dock = DockStyle.Left;
            panel_left.Location = new Point(0, 0);
            panel_left.Name = "panel_left";
            panel_left.Size = new Size(554, 558);
            panel_left.TabIndex = 3;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new Point(419, 62);
            label1.Name = "label1";
            label1.Size = new Size(63, 15);
            label1.TabIndex = 32;
            label1.Text = "Offset /sec";
            // 
            // label2
            // 
            label2.AutoSize = true;
            label2.Location = new Point(339, 62);
            label2.Name = "label2";
            label2.Size = new Size(39, 15);
            label2.TabIndex = 31;
            label2.Text = "Count";
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1166, 580);
            Controls.Add(panel_right);
            Controls.Add(panel_left);
            Controls.Add(statusStrip_main);
            MinimumSize = new Size(1000, 489);
            Name = "Form1";
            Text = "Simple scanner";
            Load += Form1_Load;
            groupBox_stars.ResumeLayout(false);
            groupBox_stars.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_port).EndInit();
            statusStrip_main.ResumeLayout(false);
            statusStrip_main.PerformLayout();
            groupBox_devices.ResumeLayout(false);
            groupBox_devices.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_decimals).EndInit();
            groupBox_axis.ResumeLayout(false);
            groupBox_axis.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_rel).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_abs).EndInit();
            groupBox_counter.ResumeLayout(false);
            groupBox_counter.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_countdwell).EndInit();
            groupBox_scan.ResumeLayout(false);
            groupBox_scan.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_start).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_end).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_step).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_scandwell).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDown_backlash).EndInit();
            ((System.ComponentModel.ISupportInitialize)chart_scan).EndInit();
            panel_chartbar.ResumeLayout(false);
            panel_right.ResumeLayout(false);
            panel_left.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private TextBox textBox_server;
        private GroupBox groupBox_stars;
        private NumericUpDown numericUpDown_port;
        private TextBox textBox_keyword;
        private TextBox textBox_node;
        private TextBox textBox_connstatus;
        private Label label_node;
        private Label label_keyword;
        private Label label_port;
        private Label label_address;
        private Button button_connect;
        private CheckBox checkBox_usekeyword;
        private StatusStrip statusStrip_main;
        private ToolStripStatusLabel toolStripStatusLabel_message;
        private GroupBox groupBox_devices;
        private Button button_refresh;
        private ComboBox comboBox_counter;
        private ComboBox comboBox_axisparent;
        private Label label_counter;
        private Label label_axis;
        private ComboBox comboBox_axischild;
        private Label label_parentnode;
        private Button button_counterset;
        private Button button_axisset;
        private GroupBox groupBox_axis;
        private Label label_childnode;
        private NumericUpDown numericUpDown_decimals;
        private Label label_decimals;
        private TextBox textBox_pv;
        private Label label_presentvalue;
        private TextBox textBox_axisbusy;
        private NumericUpDown numericUpDown_abs;
        private Button button_moveabs;
        private Button button_cw;
        private Button button_ccw;
        private NumericUpDown numericUpDown_rel;
        private TextBox textBox_axischild;
        private RadioButton radioButton_axischild_manual;
        private RadioButton radioButton_axischild_list;
        private Button button_axisstop;
        private GroupBox groupBox_counter;
        private TextBox textBox_counterbusy;
        private Button button_countoffset;
        private Button button_counterstop;
        private Button button_count;
        private NumericUpDown numericUpDown_countdwell;
        private ComboBox comboBox_count1;
        private TextBox textBox_pulse1;
        private TextBox textBox_pulse2;
        private ComboBox comboBox_count2;
        private TextBox textBox_offset2;
        private TextBox textBox_offset1;
        private RadioButton radioButton_gross;
        private RadioButton radioButton_net;
        private Label label_offset;
        private Label label_count;

        private GroupBox groupBox_scan;
        private Label label_scanstart;
        private Label label_scanend;
        private Label label_scanstep;
        private Label label_scandwell;
        private Label label_scanbacklash;
        private Label label_scanchannel;
        private NumericUpDown numericUpDown_start;
        private NumericUpDown numericUpDown_end;
        private NumericUpDown numericUpDown_step;
        private NumericUpDown numericUpDown_scandwell;
        private NumericUpDown numericUpDown_backlash;
        private ComboBox comboBox_scanch;
        private CheckBox checkBox_net;
        private Button button_scan;
        private Button button_scanstop;
        private TextBox textBox_scanstatus;
        private System.Windows.Forms.DataVisualization.Charting.Chart chart_scan;
        private Panel panel_left;
        private Panel panel_right;
        private Panel panel_chartbar;
        private Button button_savecsv;
        private Label label1;
        private Label label2;
    }
}
