using System.Text.Json.Serialization;

namespace YMH219_Chatbot
{
    // Konuşmadaki tek bir mesaj. Ollama'ya giden JSON'da sadece "role" ve "content" kullanılır.
    public class ChatMessage
    {
        // Mesajı kim yazdı: "system" (bot talimatı), "user" (kullanıcı) veya "assistant" (bot)
        [JsonPropertyName("role")]
        public string Role { get; set; } = "user";

        [JsonPropertyName("content")]
        public string Content { get; set; } = "";

        // Ekranda ve kayıt dosyasında kullanılır; Ollama'ya gönderilmez
        [JsonPropertyName("time")]
        public DateTime Time { get; set; } = DateTime.Now;

        public const string SystemRole = "system";
        public const string UserRole = "user";
        public const string AssistantRole = "assistant";

        public ChatMessage()
        {
        }

        public ChatMessage(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }
}
