using System;
using System.Drawing;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class LoginForm : Form
    {
        private TextBox userBox;
        private TextBox passBox;
        private TextBox confirmBox;
        private Label errorLabel;
        private Button primaryButton;
        private Button loginTab;
        private Button registerTab;
        private Button guestButton;
        private Label confirmLabel;
        private bool registering;

        public Account SelectedAccount { get; private set; }

        public LoginForm()
        {
            Text = "五大联赛经理 · 本地账号";
            Width = 620;
            Height = 590;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Theme.Bg;
            ForeColor = Theme.Ink;
            Font = Theme.F(9.2f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Label brand = new Label();
            brand.Text = "5L";
            brand.Font = Theme.FB(22f);
            brand.ForeColor = Theme.Gold;
            brand.SetBounds(38, 26, 58, 44);
            Controls.Add(brand);

            Label title = new Label();
            title.Text = "五大联赛经理";
            title.Font = Theme.FB(19f);
            title.ForeColor = Theme.Ink;
            title.SetBounds(104, 24, 300, 36);
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "本地生涯账号 · 存档按账号隔离";
            subtitle.Font = Theme.F(8.4f);
            subtitle.ForeColor = Theme.Muted;
            subtitle.SetBounds(106, 68, 340, 20);
            Controls.Add(subtitle);

            loginTab = MakeTab("登录", 38, 108, delegate { SetMode(false); });
            registerTab = MakeTab("注册", 132, 108, delegate { SetMode(true); });
            Controls.Add(loginTab);
            Controls.Add(registerTab);

            AddField("账号", 38, 166, out userBox);
            AddField("密码", 38, 232, out passBox);
            passBox.UseSystemPasswordChar = true;

            confirmLabel = new Label();
            confirmLabel.Text = "确认密码";
            confirmLabel.Font = Theme.F(8.2f);
            confirmLabel.ForeColor = Theme.Muted;
            confirmLabel.SetBounds(38, 298, 120, 20);
            Controls.Add(confirmLabel);

            confirmBox = new TextBox();
            confirmBox.Font = Theme.F(11f);
            confirmBox.BackColor = Theme.Panel2;
            confirmBox.ForeColor = Theme.Ink;
            confirmBox.BorderStyle = BorderStyle.FixedSingle;
            confirmBox.UseSystemPasswordChar = true;
            confirmBox.SetBounds(38, 320, 520, 30);
            Controls.Add(confirmBox);

            errorLabel = new Label();
            errorLabel.Font = Theme.F(8.2f);
            errorLabel.ForeColor = Theme.Red;
            errorLabel.SetBounds(38, 400, 520, 22);
            Controls.Add(errorLabel);

            primaryButton = new Button();
            primaryButton.Text = "登录";
            primaryButton.Font = Theme.FB(10f);
            primaryButton.FlatStyle = FlatStyle.Flat;
            primaryButton.FlatAppearance.BorderSize = 0;
            primaryButton.BackColor = Theme.Gold;
            primaryButton.ForeColor = Color.FromArgb(18, 24, 36);
            primaryButton.SetBounds(38, 430, 520, 44);
            primaryButton.Click += delegate { Submit(); };
            Controls.Add(primaryButton);

            guestButton = new Button();
            guestButton.Text = "游客进入旧存档";
            guestButton.Font = Theme.F(8.4f);
            guestButton.FlatStyle = FlatStyle.Flat;
            guestButton.FlatAppearance.BorderSize = 1;
            guestButton.FlatAppearance.BorderColor = Theme.Line;
            guestButton.BackColor = Theme.Panel;
            guestButton.ForeColor = Theme.Muted;
            guestButton.SetBounds(38, 490, 220, 32);
            guestButton.Visible = Storage.HasLegacySave();
            guestButton.Click += delegate
            {
                SelectedAccount = new Account { Username = "游客" };
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(guestButton);

            Label note = new Label();
            note.Text = "账号只保存在这台电脑；密码使用 PBKDF2 派生存储。";
            note.Font = Theme.F(7.4f);
            note.ForeColor = Theme.Dim;
            note.SetBounds(38, 532, 540, 20);
            Controls.Add(note);

            AcceptButton = primaryButton;
            SetMode(!AccountStore.HasAccounts());
        }

        private Button MakeTab(string text, int x, int y, Action action)
        {
            Button button = new Button();
            button.Text = text;
            button.Font = Theme.FB(9.2f);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.SetBounds(x, y, 86, 32);
            button.Click += delegate { action(); };
            return button;
        }

        private void AddField(string label, int x, int y, out TextBox box)
        {
            Label caption = new Label();
            caption.Text = label;
            caption.Font = Theme.F(8.2f);
            caption.ForeColor = Theme.Muted;
            caption.SetBounds(x, y, 120, 20);
            Controls.Add(caption);

            box = new TextBox();
            box.Font = Theme.F(11f);
            box.BackColor = Theme.Panel2;
            box.ForeColor = Theme.Ink;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.SetBounds(x, y + 22, 520, 30);
            Controls.Add(box);
        }

        private void SetMode(bool register)
        {
            registering = register;
            confirmLabel.Visible = register;
            confirmBox.Visible = register;
            primaryButton.Text = register ? "创建账号" : "登录";
            loginTab.BackColor = register ? Theme.Panel : Theme.Gold;
            loginTab.ForeColor = register ? Theme.Muted : Color.FromArgb(18, 24, 36);
            registerTab.BackColor = register ? Theme.Gold : Theme.Panel;
            registerTab.ForeColor = register ? Color.FromArgb(18, 24, 36) : Theme.Muted;
            errorLabel.Text = "";
            if (register)
            {
                Height = 640;
                primaryButton.Top = 484;
                guestButton.Top = 544;
                errorLabel.Top = 400;
                foreach (Control control in Controls)
                {
                    Label label = control as Label;
                    if (label != null && label.Text.StartsWith("账号只保存在")) label.Top = 586;
                }
            }
            else
            {
                Height = 520;
                primaryButton.Top = 332;
                guestButton.Top = 410;
                errorLabel.Top = 378;
                foreach (Control control in Controls)
                {
                    Label label = control as Label;
                    if (label != null && label.Text.StartsWith("账号只保存在")) label.Top = 452;
                }
            }
        }

        private void Submit()
        {
            errorLabel.Text = "";
            string user = userBox.Text.Trim();
            string password = passBox.Text;
            string error;
            Account account;
            if (registering)
            {
                if (password != confirmBox.Text)
                {
                    errorLabel.Text = "两次输入的密码不一致";
                    return;
                }
                account = AccountStore.Register(user, password, out error);
                if (account == null) { errorLabel.Text = error; return; }
            }
            else
            {
                account = AccountStore.Login(user, password, out error);
                if (account == null) { errorLabel.Text = error; return; }
            }
            SelectedAccount = account;
            DialogResult = DialogResult.OK;
            Close();
        }

        public static Account ShowLogin()
        {
            using (LoginForm form = new LoginForm())
            {
                return form.ShowDialog() == DialogResult.OK ? form.SelectedAccount : null;
            }
        }
    }
}
