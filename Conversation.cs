using System.Text;
using System.Text.Json;

namespace YMH219_Chatbot
{
    // Konuşma geçmişi. Bot önceki mesajları "hatırlasın" diye her istekte bu listenin tamamı gönderilir.
    public class Conversation
    {
        private readonly List<ChatMessage> messages = new List<ChatMessage>();

        private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { WriteIndented = true };

        public IReadOnlyList<ChatMessage> Messages => messages;

        // Sistem mesajı hariç mesaj sayısı (ekranda gösterilen)
        public int VisibleCount => messages.Count(m => m.Role != ChatMessage.SystemRole);

        // Yeni bir konuşma başlatır; varsa bot rolünü ilk mesaj olarak ekler
        public void Reset(BotRole? role)
        {
            messages.Clear();
            if (role != null)
                messages.Add(new ChatMessage(ChatMessage.SystemRole, role.Instruction));
        }

        // Konuşmayı silmeden bot rolünü değiştirir
        public void SetRole(BotRole role)
        {
            messages.RemoveAll(m => m.Role == ChatMessage.SystemRole);
            messages.Insert(0, new ChatMessage(ChatMessage.SystemRole, role.Instruction));
        }

        public void Add(ChatMessage message)
        {
            messages.Add(message);
        }

        // Yanıt alınamadıysa son kullanıcı mesajını geri al (geçmiş bozulmasın)
        public void RemoveLastIfUser()
        {
            if (messages.Count > 0 && messages[^1].Role == ChatMessage.UserRole)
                messages.RemoveAt(messages.Count - 1);
        }

        // Konuşmayı JSON olarak kaydeder (sonra tekrar açılabilir)
        public void SaveJson(string path)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(messages, jsonOptions), Encoding.UTF8);
        }

        // Okunabilir metin olarak kaydeder
        public void SaveText(string path, string botName)
        {
            StringBuilder text = new StringBuilder();
            foreach (ChatMessage message in messages.Where(m => m.Role != ChatMessage.SystemRole))
            {
                string who = message.Role == ChatMessage.UserRole ? "Sen" : botName;
                text.AppendLine($"[{message.Time:dd.MM.yyyy HH:mm}] {who}:");
                text.AppendLine(message.Content);
                text.AppendLine();
            }

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        // Kaydedilmiş JSON konuşmayı açar. Dosya bozuksa InvalidDataException fırlatır.
        public void LoadJson(string path)
        {
            List<ChatMessage>? loaded;
            try
            {
                loaded = JsonSerializer.Deserialize<List<ChatMessage>>(File.ReadAllText(path, Encoding.UTF8), jsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Dosya geçerli bir sohbet kaydı değil.", ex);
            }

            if (loaded == null)
                throw new InvalidDataException("Dosya boş.");

            messages.Clear();
            messages.AddRange(loaded.Where(m => m != null && !string.IsNullOrEmpty(m.Role)));
        }
    }
}
