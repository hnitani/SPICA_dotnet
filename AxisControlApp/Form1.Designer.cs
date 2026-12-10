namespace AxisControlApp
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
            button_quit = new Button();
            button_copy = new Button();
            SuspendLayout();
            // 
            // button_quit
            // 
            button_quit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            button_quit.Location = new Point(893, 98);
            button_quit.Name = "button_quit";
            button_quit.Size = new Size(75, 23);
            button_quit.TabIndex = 1;
            button_quit.Text = "Quit";
            button_quit.UseVisualStyleBackColor = true;
            button_quit.Click += ButtonQuit_Click;
            // 
            // button_copy
            // 
            button_copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            button_copy.Location = new Point(12, 98);
            button_copy.Name = "button_copy";
            button_copy.Size = new Size(75, 23);
            button_copy.TabIndex = 2;
            button_copy.Text = "Copy";
            button_copy.UseVisualStyleBackColor = true;
            button_copy.Click += ButtonCopy_Click;
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(980, 133);
            Controls.Add(button_copy);
            Controls.Add(button_quit);
            Name = "Form1";
            Text = "STARS Axis Controller";
            Load += Form1_Load;
            ResumeLayout(false);
        }

        #endregion
        private Button button_quit;
        private Button button_copy;
    }
}
