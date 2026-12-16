using System.Text;

namespace YMH219_Chatbot
{
    // Ana pencere: model ve bot rolü seçimi, sohbet alanı, mesaj yazma,
    // akışlı cevap, durdurma, yeni sohbet ve sohbeti kaydetme/açma. Arayüz kodla oluşturulmuştur (BuildUi).
    public class MainForm : Form
    {
        // Pembe - mint renk paleti
        private static readonly Color PinkColor = Color.FromArgb(236, 64, 122);
        private static readonly Color MintColor = Color.FromArgb(38, 166, 154);
        private static readonly Color LightMintColor = Color.FromArgb(77, 182, 172);
        private static readonly Color LavenderColor = Color.FromArgb(171, 130, 220);
        private static readonly Color RedColor = Color.FromArgb(239, 83, 80);
        private static readonly Color GrayColor = Color.FromArgb(176, 176, 176);
        private static readonly Color DisabledColor = Color.FromArgb(215, 215, 215);
        private static readonly Color TextColor = Color.FromArgb(55, 45, 50);

        private readonly ChatServisi service = new ChatServisi();
        private readonly Conversation conversation = new Conversation();

        private CancellationTokenSource? generation;   // Süren cevabı durdurmak için
        private readonly StringBuilder currentAnswer = new StringBuilder(); // Gelmekte olan cevap
        private bool isBusy = false;

        private ComboBox cmbModel = null!;
        private Button btnRefresh = null!;
        private ComboBox cmbRole = null!;
        private RichTextBox rtbChat = null!;
        private TextBox txtInput = null!;
        private Button btnSend = null!;
        private Button btnNew = null!;
        private Button btnSave = null!;
        private Button btnOpen = null!;
        private Label lblInfo = null!;
        private Label lblStatus = null!;

        private string ModelName => cmbModel.SelectedItem as string ?? "";
        private BotRole SelectedRole => (BotRole)cmbRole.SelectedItem!;

        public MainForm()
        {
            BuildUi();

            btnSend.Click += async (s, e) => await SendOrStopAsync();
            btnRefresh.Click += async (s, e) => await LoadModelsAsync();
            btnNew.Click += (s, e) => NewChat(ask: true);
            btnSave.Click += (s, e) => SaveChat();
            btnOpen.Click += (s, e) => OpenChat();
            cmbRole.SelectedIndexChanged += (s, e) => ChangeRole();
            txtInput.KeyDown += TxtInput_KeyDown;
            Shown += async (s, e) => await LoadModelsAsync();
            FormClosing += MainForm_FormClosing;

            NewChat(ask: false);
        }

        #region Modeller

        // Ollama'daki modelleri listeler; Ollama kapalıysa anlaşılır hata gösterir
        private async Task LoadModelsAsync()
        {
            btnRefresh.Enabled = false;
            SetStatus("Ollama'ya bağlanılıyor, modeller yükleniyor...", Color.DimGray);

            try
            {
                List<string> models = await service.GetModelsAsync();

                cmbModel.Items.Clear();
                foreach (string model in models)
                    cmbModel.Items.Add(model);

                if (models.Count == 0)
                {
                    SetStatus("Ollama'da yüklü model yok. Komut isteminde örn. \"ollama pull gemma4:e4b\" yazın.", RedColor);
                }
                else
                {
                    // Varsa gemma modelini, yoksa ilk modeli seç
                    int index = models.FindIndex(m => m.StartsWith("gemma", StringComparison.OrdinalIgnoreCase));
                    cmbModel.SelectedIndex = index >= 0 ? index : 0;
                    SetStatus($"Ollama'ya bağlandı. {models.Count} model bulundu. Mesajınızı yazıp Enter'a basın.", MintColor);
                }
            }
            catch (ChatException ex)
            {
                cmbModel.Items.Clear();
                SetStatus(ex.Message, RedColor);
                AppendNotice("⚠ " + ex.Message + " Sonra ↻ butonuna basın.", RedColor);
            }
            finally
            {
                btnRefresh.Enabled = true;
                UpdateControls();
            }
        }

        #endregion

        #region Mesaj gönderme

        private async void TxtInput_KeyDown(object? sender, KeyEventArgs e)
        {
            // Enter: gönder · Shift+Enter: yeni satır
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                if (!isBusy)
                    await SendOrStopAsync();
            }
        }

        // Cevap yazılırken buton "Durdur" olur
        private async Task SendOrStopAsync()
        {
            if (isBusy)
            {
                generation?.Cancel();
                return;
            }

            string text = txtInput.Text.Trim();
            if (text.Length == 0)
                return;

            if (text.StartsWith('/') && HandleCommand(text))
            {
                txtInput.Clear();
                return;
            }

            if (ModelName.Length == 0)
            {
                MessageBox.Show("Model seçili değil. Ollama'nın açık olduğundan emin olup ↻ butonuna basın.", "Model yok",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 1) Kullanıcının mesajını geçmişe ve ekrana ekle
            ChatMessage userMessage = new ChatMessage(ChatMessage.UserRole, text);
            conversation.Add(userMessage);
            AppendMessage(userMessage);
            txtInput.Clear();

            // 2) Bot cevabı için başlık yaz, gelen parçaları altına ekleyeceğiz
            AppendHeader(BotName, MintColor, DateTime.Now);
            currentAnswer.Clear();
            int answerStart = rtbChat.TextLength; // Cevap bitince bu noktadan sonrasını biçimli olarak yeniden yazacağız

            generation = new CancellationTokenSource();
            SetBusy(true);
            SetStatus($"{ModelName} yazıyor... (Durdur ile kesebilirsiniz)", Color.DimGray);

            try
            {
                // 3) Bütün geçmişi gönder: model önceki mesajları bu sayede hatırlar
                string answer = await service.SendAsync(ModelName, conversation.Messages, OnAnswerPart, generation.Token);

                conversation.Add(new ChatMessage(ChatMessage.AssistantRole, answer));

                // Ham yazılan cevabı silip Markdown'ı (başlık, kalın, madde) biçimlendirerek yeniden yaz
                RemoveTextFrom(answerStart);
                AppendFormatted(answer);
                AppendText(Environment.NewLine + Environment.NewLine, TextColor, FontStyle.Regular);
                SetStatus("Cevap tamamlandı.", MintColor);
            }
            catch (OperationCanceledException)
            {
                // Durduruldu: yarım cevabı da geçmişe ekle ki bağlam bozulmasın
                if (currentAnswer.Length > 0)
                    conversation.Add(new ChatMessage(ChatMessage.AssistantRole, currentAnswer.ToString()));
                else
                    conversation.RemoveLastIfUser();

                AppendText(" [durduruldu]" + Environment.NewLine + Environment.NewLine, Color.Gray, FontStyle.Italic);
                SetStatus("Cevap durduruldu.", Color.DarkOrange);
            }
            catch (ChatException ex)
            {
                // Hata: kullanıcının mesajını geçmişten geri al ve kutuya geri koy, tekrar deneyebilsin
                conversation.RemoveLastIfUser();
                txtInput.Text = text;
                AppendText("⚠ " + ex.Message + Environment.NewLine + Environment.NewLine, RedColor, FontStyle.Italic);
                SetStatus(ex.Message, RedColor);
                MessageBox.Show(ex.Message, "Cevap alınamadı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                generation?.Dispose();
                generation = null;
                SetBusy(false);
                txtInput.Focus();
            }
        }

        // Modelden gelen her parça (kelime/hece) burada ekrana yazılır.
        // Servis await'lerinde arayüz bağlamını koruduğu için bu metot zaten arayüz iş parçacığında çalışır;
        // yine de başka bir iş parçacığından gelirse güvenli şekilde arayüze aktarılır.
        private void OnAnswerPart(string part)
        {
            if (InvokeRequired)
            {
                Invoke(() => OnAnswerPart(part));
                return;
            }

            currentAnswer.Append(part);
            AppendText(part, TextColor, FontStyle.Regular);
        }

        // Komutlar: /temizle, /kaydet, /yardim
        private bool HandleCommand(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "/temizle":
                    NewChat(ask: false);
                    return true;

                case "/kaydet":
                    SaveChat();
                    return true;

                case "/yardim":
                case "/yardım":
                    AppendNotice("Komutlar: /temizle (geçmişi siler) · /kaydet (sohbeti kaydeder) · /yardim (bu mesaj). " +
                                 "Enter: gönder · Shift+Enter: yeni satır", Color.Gray);
                    return true;

                default:
                    return false; // Komut değilse normal mesaj olarak gönderilir
            }
        }

        #endregion

        #region Sohbet işlemleri

        // Geçmişi temizleyip yeni konuşma başlatır
        private void NewChat(bool ask)
        {
            if (ask && conversation.VisibleCount > 0 &&
                MessageBox.Show("Sohbet geçmişi silinecek. Emin misiniz?", "Yeni sohbet",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            conversation.Reset(SelectedRole);
            rtbChat.Clear();
            AppendNotice($"Yeni sohbet başladı · Bot rolü: {SelectedRole.Name} · Komutlar için /yardim yazın.", Color.Gray);
            UpdateControls();
            txtInput.Focus();
        }

        // Rol değişince konuşma silinmez, sadece botun talimatı güncellenir
        private void ChangeRole()
        {
            conversation.SetRole(SelectedRole);
            AppendNotice($"Bot rolü değişti: {SelectedRole.Name}", Color.Gray);
        }

        private void SaveChat()
        {
            if (conversation.VisibleCount == 0)
            {
                MessageBox.Show("Kaydedilecek mesaj yok.", "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "Sohbeti kaydet",
                Filter = "Sohbet dosyası - tekrar açılabilir (*.json)|*.json|Metin dosyası (*.txt)|*.txt",
                FileName = $"sohbet_{DateTime.Now:yyyyMMdd_HHmmss}"
            };

            if (dialog.ShowDialog() != DialogResult.OK)
                return;

            try
            {
                if (dialog.FilterIndex == 2)
                    conversation.SaveText(dialog.FileName, BotName);
                else
                    conversation.SaveJson(dialog.FileName);

                SetStatus("Sohbet kaydedildi: " + dialog.FileName, MintColor);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show("Dosya kaydedilemedi.\n\nAyrıntı: " + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Kaydedilmiş bir .json sohbeti açar; bot kaldığı yerden devam eder
        private void OpenChat()
        {
            using OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "Kaydedilmiş sohbeti aç",
                Filter = "Sohbet dosyası (*.json)|*.json"
            };

            if (dialog.ShowDialog() != DialogResult.OK)
                return;

            try
            {
                conversation.LoadJson(dialog.FileName);
                RenderConversation();
                SetStatus($"Sohbet açıldı ({conversation.VisibleCount} mesaj). Kaldığınız yerden devam edebilirsiniz.", MintColor);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                MessageBox.Show("Sohbet dosyası açılamadı.\n\nAyrıntı: " + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            UpdateControls();
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            generation?.Cancel();
            service.Dispose();
        }

        #endregion

        #region Sohbet alanına yazma

        private string BotName => ModelName.Length > 0 ? $"Bot ({ModelName})" : "Bot";

        // Bütün konuşmayı baştan çizer (sohbet dosyası açılınca)
        private void RenderConversation()
        {
            rtbChat.Clear();
            foreach (ChatMessage message in conversation.Messages)
            {
                if (message.Role == ChatMessage.SystemRole)
                    AppendNotice("Bot talimatı: " + message.Content, Color.Gray);
                else
                    AppendMessage(message);
            }
        }

        private void AppendMessage(ChatMessage message)
        {
            bool isUser = message.Role == ChatMessage.UserRole;
            AppendHeader(isUser ? "Sen" : BotName, isUser ? PinkColor : MintColor, message.Time);

            if (isUser)
                AppendText(message.Content, TextColor, FontStyle.Regular);
            else
                AppendFormatted(message.Content);

            AppendText(Environment.NewLine + Environment.NewLine, TextColor, FontStyle.Regular);
        }

        private void AppendHeader(string who, Color color, DateTime time)
        {
            AppendText(who, color, FontStyle.Bold);
            AppendText($"  {time:HH:mm}" + Environment.NewLine, Color.Gray, FontStyle.Regular);
        }

        private void AppendNotice(string text, Color color)
        {
            AppendText(text + Environment.NewLine + Environment.NewLine, color, FontStyle.Italic);
        }

        // Sohbet kutusunda verilen konumdan sonuna kadar olan yazıyı siler.
        // Kutu salt okunur (ReadOnly) olduğunda Windows silmeyi yok saydığı için kilidi kısa süreliğine açıyoruz.
        private void RemoveTextFrom(int start)
        {
            if (start < 0 || start >= rtbChat.TextLength)
                return;

            rtbChat.ReadOnly = false;
            rtbChat.Select(start, rtbChat.TextLength - start);
            rtbChat.SelectedText = "";
            rtbChat.ReadOnly = true;
        }

        // Basit Markdown biçimlendirme: "# Başlık" → kalın pembe, "- madde" → "• madde", **kalın** → kalın
        private void AppendFormatted(string markdown)
        {
            string[] lines = markdown.Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();

                if (trimmed.StartsWith('#'))
                {
                    // Başlık: baştaki # işaretlerini at, kalın ve pembe yaz
                    AppendText(trimmed.TrimStart('#').Trim().Replace("**", ""), PinkColor, FontStyle.Bold);
                }
                else
                {
                    if (trimmed.StartsWith("* ") || trimmed.StartsWith("- "))
                        line = new string(' ', line.Length - trimmed.Length) + "• " + trimmed[2..];

                    AppendInlineBold(line);
                }

                if (i < lines.Length - 1)
                    AppendText(Environment.NewLine, TextColor, FontStyle.Regular);
            }
        }

        // Satırı ** işaretlerine göre parçalar: çift sıradaki parçalar normal, tek sıradakiler kalın
        private void AppendInlineBold(string line)
        {
            string[] pieces = line.Split("**");
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Length > 0)
                    AppendText(pieces[i], TextColor, i % 2 == 1 ? FontStyle.Bold : FontStyle.Regular);
            }
        }

        // Sohbet kutusunun sonuna renkli/biçimli yazı ekler ve en alta kaydırır
        private void AppendText(string text, Color color, FontStyle style)
        {
            rtbChat.SelectionStart = rtbChat.TextLength;
            rtbChat.SelectionLength = 0;
            rtbChat.SelectionColor = color;
            rtbChat.SelectionFont = new Font(rtbChat.Font, style);
            rtbChat.AppendText(text);
            rtbChat.ScrollToCaret();
        }

        #endregion

        #region Yardımcı metotlar

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            btnSend.Text = busy ? "■ Durdur" : "Gönder ➤";
            btnSend.BackColor = busy ? RedColor : PinkColor;
            UpdateControls();
        }

        private void UpdateControls()
        {
            bool hasModel = ModelName.Length > 0;
            btnSend.Enabled = isBusy || hasModel;
            cmbModel.Enabled = !isBusy;
            cmbRole.Enabled = !isBusy;
            btnRefresh.Enabled = !isBusy;
            btnNew.Enabled = !isBusy;
            btnSave.Enabled = !isBusy && conversation.VisibleCount > 0;
            btnOpen.Enabled = !isBusy;
            lblInfo.Text = $"{conversation.VisibleCount} mesaj · bağlam olarak her seferinde modele gönderilir";
        }

        private void SetStatus(string text, Color color)
        {
            lblStatus.Text = "Durum: " + text;
            lblStatus.ForeColor = color;
        }

        #endregion

        #region Arayüz

        private void BuildUi()
        {
            Text = "LLM Sohbet Botu (Ollama)";
            ClientSize = new Size(1000, 640);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5F);
            DoubleBuffered = true;
            BackgroundImage = PinkBackground.Create(ClientSize);
            BackgroundImageLayout = ImageLayout.None;

            // Üst satır: model ve rol
            Label lblModel = CreateTitle("Model:", PinkColor, new Point(15, 20));
            cmbModel = new ComboBox
            {
                Location = new Point(80, 16),
                Width = 230,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F)
            };
            btnRefresh = new Button
            {
                Text = "↻",
                Location = new Point(316, 14),
                Size = new Size(38, 31),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = PinkColor,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnRefresh.FlatAppearance.BorderColor = Color.FromArgb(240, 180, 200);

            Label lblRole = CreateTitle("Bot rolü:", MintColor, new Point(380, 20));
            cmbRole = new ComboBox
            {
                Location = new Point(460, 16),
                Width = 260,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F)
            };
            foreach (BotRole role in BotRole.All)
                cmbRole.Items.Add(role);
            cmbRole.SelectedIndex = 0;

            // Sohbet alanı
            rtbChat = new RichTextBox
            {
                Location = new Point(15, 58),
                Size = new Size(970, 425),
                ReadOnly = true,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 11F),
                ForeColor = TextColor
            };

            // Mesaj yazma
            txtInput = new TextBox
            {
                Location = new Point(15, 493),
                Size = new Size(800, 62),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 11F),
                ForeColor = TextColor,
                PlaceholderText = "Mesajınızı yazın... (Enter: gönder · Shift+Enter: yeni satır · /yardim)"
            };
            btnSend = CreateButton("Gönder ➤", PinkColor, new Point(825, 493), 160, 62);
            btnSend.Font = new Font("Segoe UI", 11F, FontStyle.Bold);

            // Alt satır
            btnNew = CreateButton("Yeni Sohbet", GrayColor, new Point(15, 565), 150, 36);
            btnSave = CreateButton("Sohbeti Kaydet", MintColor, new Point(175, 565), 150, 36);
            btnOpen = CreateButton("Sohbet Aç", LavenderColor, new Point(335, 565), 150, 36);
            lblInfo = new Label { Location = new Point(500, 575), AutoSize = true, ForeColor = Color.DimGray };

            lblStatus = new Label
            {
                Location = new Point(15, 608),
                Size = new Size(970, 28),
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = TextColor,
                Text = "Durum: Başlatılıyor..."
            };

            Controls.AddRange(new Control[]
            {
                lblModel, cmbModel, btnRefresh, lblRole, cmbRole,
                rtbChat, txtInput, btnSend, btnNew, btnSave, btnOpen, lblInfo, lblStatus
            });

            // Yazıların arkasında düz renk kutu kalmasın, desen görünsün
            foreach (Control control in Controls)
            {
                if (control is Label)
                    control.BackColor = Color.Transparent;
            }

            ActiveControl = txtInput;
        }

        private static Label CreateTitle(string text, Color color, Point location)
        {
            return new Label
            {
                Text = text,
                Location = location,
                AutoSize = true,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = color
            };
        }

        // Düz, renkli bir buton oluşturur; pasifken otomatik griye döner
        private static Button CreateButton(string text, Color color, Point location, int width, int height)
        {
            Button button = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = color,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.EnabledChanged += (s, e) =>
            {
                if (!button.Enabled)
                    button.BackColor = DisabledColor;
                else if (button.BackColor == DisabledColor)
                    button.BackColor = color;
            };
            return button;
        }

        #endregion
    }
}
