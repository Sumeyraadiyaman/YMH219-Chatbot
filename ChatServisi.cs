using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace YMH219_Chatbot
{
    // Sohbet mantığını kapsülleyen servis: yerel Ollama sunucusuna POST isteği atar,
    // konuşma geçmişini gönderir ve botun cevabını parça parça (akışlı) okur.
    // Arayüz bu sınıfın içini bilmez; sadece GetModelsAsync ve SendAsync metotlarını çağırır.
    public class ChatServisi : IDisposable
    {
        public const string DefaultBaseUrl = "http://localhost:11434";

        private readonly HttpClient httpClient;

        public ChatServisi(string baseUrl = DefaultBaseUrl)
        {
            // Büyük modeller ilk cevapta yavaş olabilir; akışlı okumada süreyi biz yönetiyoruz
            httpClient = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = Timeout.InfiniteTimeSpan };
        }

        // Bilgisayarda yüklü modellerin adlarını getirir (GET /api/tags)
        public async Task<List<string>> GetModelsAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));

                using JsonDocument document = await httpClient.GetFromJsonAsync<JsonDocument>("/api/tags", timeout.Token)
                    ?? throw new ChatException("Ollama'dan model listesi alınamadı.");

                return document.RootElement.GetProperty("models")
                    .EnumerateArray()
                    .Select(m => m.GetProperty("name").GetString() ?? "")
                    .Where(name => name.Length > 0)
                    .OrderBy(name => name)
                    .ToList();
            }
            catch (ChatException)
            {
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw; // Kullanıcı/pencere iptal etti
            }
            catch (Exception ex)
            {
                throw TranslateError(ex); // 5 saniyelik zaman aşımı dahil
            }
        }

        // Konuşmanın tamamını modele gönderir ve cevabı parça parça "onPart" ile bildirir.
        // Dönen değer: botun tam cevabı.
        public async Task<string> SendAsync(string model, IReadOnlyList<ChatMessage> history, Action<string> onPart,
                                            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(model))
                throw new ChatException("Lütfen bir model seçin.");

            // Ollama'nın beklediği gövde: { "model": "...", "messages": [ {role, content}, ... ], "stream": true }
            var body = new
            {
                model,
                messages = history.Select(m => new { role = m.Role, content = m.Content }),
                stream = true
            };

            try
            {
                using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/api/chat")
                {
                    Content = JsonContent.Create(body)
                };

                // ResponseHeadersRead: cevabın tamamını beklemeden, geldikçe okumaya başla
                using HttpResponseMessage response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    string errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                    throw new ChatException(DescribeHttpError(response.StatusCode, errorBody, model));
                }

                await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using StreamReader reader = new StreamReader(stream);

                System.Text.StringBuilder answer = new System.Text.StringBuilder();

                // Her satır ayrı bir JSON: { "message": { "content": "Mer" }, "done": false }
                while (await reader.ReadLineAsync(cancellationToken) is string line)
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    using JsonDocument part = JsonDocument.Parse(line);
                    JsonElement root = part.RootElement;

                    if (root.TryGetProperty("error", out JsonElement error))
                        throw new ChatException("Model hata verdi: " + error.GetString());

                    if (root.TryGetProperty("message", out JsonElement message) &&
                        message.TryGetProperty("content", out JsonElement content))
                    {
                        string text = content.GetString() ?? "";
                        if (text.Length > 0)
                        {
                            answer.Append(text);
                            onPart(text);
                        }
                    }

                    if (root.TryGetProperty("done", out JsonElement done) && done.GetBoolean())
                        break;
                }

                if (answer.Length == 0)
                    throw new ChatException("Model boş bir cevap döndürdü. Tekrar deneyin.");

                return answer.ToString();
            }
            catch (ChatException)
            {
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw; // Kullanıcı "Durdur"a bastı
            }
            catch (Exception ex)
            {
                throw TranslateError(ex);
            }
        }

        // Teknik hataları kullanıcının anlayacağı mesajlara çevirir
        private static ChatException TranslateError(Exception ex)
        {
            return ex switch
            {
                HttpRequestException { InnerException: SocketException } =>
                    new ChatException("Ollama'ya bağlanılamadı. Ollama uygulamasının açık olduğundan emin olun " +
                                      "(Başlat menüsünden Ollama'yı açın veya komut isteminde \"ollama serve\" yazın).", ex),
                HttpRequestException =>
                    new ChatException("Ollama ile iletişim kurulamadı: " + ex.Message, ex),
                OperationCanceledException =>
                    new ChatException("Ollama zamanında yanıt vermedi. Uygulamanın açık olduğunu kontrol edin.", ex),
                JsonException or KeyNotFoundException or InvalidOperationException =>
                    new ChatException("Ollama'dan beklenmeyen bir cevap geldi.", ex),
                IOException =>
                    new ChatException("Bağlantı yarıda kesildi. Ollama kapanmış olabilir.", ex),
                _ => new ChatException("Beklenmeyen bir hata oluştu: " + ex.Message, ex)
            };
        }

        private static string DescribeHttpError(HttpStatusCode status, string body, string model)
        {
            if (status == HttpStatusCode.NotFound)
                return $"\"{model}\" modeli bulunamadı. Komut isteminde \"ollama pull {model}\" ile indirebilirsiniz.";

            string detail = body;
            try
            {
                using JsonDocument document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("error", out JsonElement error))
                    detail = error.GetString() ?? body;
            }
            catch (JsonException)
            {
                // Gövde JSON değilse olduğu gibi göster
            }

            return $"Ollama hata döndürdü ({(int)status}): {detail}";
        }

        public void Dispose()
        {
            httpClient.Dispose();
        }
    }

    // Kullanıcıya gösterilecek anlaşılır mesajı taşıyan sohbet hatası
    public class ChatException : Exception
    {
        public ChatException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }
}
