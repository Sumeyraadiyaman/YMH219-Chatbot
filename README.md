# YMH219 - Chatbot

Nesne Tabanlı Programlama (YMH219) dersi kapsamında geliştirilmiş, **büyük dil modeli (LLM)** ile sohbet eden bir Windows Forms uygulamasıdır. Uygulama, bilgisayarda yerel çalışan **Ollama** sunucusuna `HttpClient` ile **POST** isteği gönderir. Konuşma geçmişini her istekte modele ileterek bağlamı korur; bot önceki mesajları hatırlar. Botun cevabı ekrana kelime kelime (akışlı) yazılır.

## Kullanılan Teknolojiler

| Teknoloji | Kullanım amacı |
|---|---|
| C# / .NET 10, Windows Forms | Uygulama ve arayüz |
| `HttpClient` + `System.Net.Http.Json` | Ollama'ya POST isteği ve JSON gövde gönderme |
| `async` / `await` | İstek sürerken arayüzün donmaması |
| `System.Text.Json` | İstek gövdesini hazırlama, akışlı cevabı ve sohbet dosyalarını çözümleme |
| **Ollama** (yerel, ücretsiz) | LLM'i bilgisayarda çalıştıran sunucu (`http://localhost:11434`) |
| Model: **gemma4:e4b** | Sohbet için kullanılan dil modeli |

Ek NuGet paketi kullanılmamıştır.

**Neden Ollama?** Ücretsizdir, internet bağlantısı ve **API anahtarı gerektirmez**; veriler bilgisayardan dışarı çıkmaz. Anahtar olmadığı için repoya yanlışlıkla anahtar yükleme riski de yoktur. Yine de `.gitignore`, ileride eklenebilecek `ayarlar.json` / `*.local.json` dosyalarını hariç tutacak şekilde ayarlanmıştır.

## Kurulum ve Çalıştırma

1. [Ollama](https://ollama.com)'yı kurun ve bir model indirin:
   ```bash
   ollama pull gemma4:e4b
   ```
2. Ollama'nın çalıştığından emin olun (görev çubuğunda simgesi görünür; ya da `ollama serve`).
3. Depoyu klonlayın:
   ```bash
   git clone https://github.com/Sumeyraadiyaman/YMH219-Chatbot.git
   ```
4. `YMH219-Chatbot.slnx` dosyasını Visual Studio ile açıp `F5` ile çalıştırın.

## Nasıl Çalışır?

Her mesajda `POST /api/chat` isteğine **o ana kadarki bütün konuşma** gönderilir:

```json
{
  "model": "gemma4:e4b",
  "messages": [
    { "role": "system",    "content": "Sen yardımsever bir asistansın..." },
    { "role": "user",      "content": "Merhaba, benim adım Sümeyra" },
    { "role": "assistant", "content": "Merhaba Sümeyra, tanıştığımıza memnun oldum." },
    { "role": "user",      "content": "Benim adım neydi?" }
  ],
  "stream": true
}
```

Model kendi başına önceki mesajları hatırlamaz. Bağlamı, uygulamanın tuttuğu `List<ChatMessage>` koleksiyonu sağlar. Cevap, her satırı ayrı bir JSON olan akış (NDJSON) halinde gelir ve parça parça ekrana yazılır.

## Özellikler

**Temel işlevler**
- Mesaj yazıp gönderme (**Enter**; yeni satır için **Shift+Enter**); botun cevabı akışlı olarak görünür.
- **Konuşma geçmişi ve bağlam:** Bot önceki mesajları hatırlar.
- Sohbet mantığı ayrı bir servis sınıfında (`ChatServisi`) kapsüllenmiştir.
- **Durdur:** Cevap yazılırken kesilebilir; yarım cevap geçmişte korunur.

**Ek özellikler**
- **Bot rolü (sistem talimatı):** Genel Asistan, NTP Ders Asistanı, İngilizce Konuşma Partneri, Kısa ve Öz. Rol sohbet ortasında değiştirilebilir.
- **Model seçimi:** Ollama'da yüklü modeller otomatik listelenir (`GET /api/tags`); ↻ ile yenilenir.
- **Sohbeti kaydetme/okuma:** `.json` (tekrar açılabilir, bot kaldığı yerden devam eder) veya `.txt` (okunabilir)
- **Geçmişi temizleme:** "Yeni Sohbet" butonu veya `/temizle` komutu (ayrıca `/kaydet`, `/yardim`)
- Cevaplardaki basit Markdown (başlık, **kalın**, madde işaretleri) biçimlendirilerek gösterilir.

**Hata yönetimi** (uygulama hiçbir durumda çökmez)
- Ollama kapalıysa nasıl açılacağını anlatan bir mesaj gösterilir; ↻ ile yeniden bağlanılır.
- Model bulunamazsa `ollama pull` komutu önerilir; servis hata döndürürse ayrıntısı gösterilir.
- Hata olduğunda kullanıcının mesajı geçmişten geri alınır ve yazı kutusuna geri konur; tekrar denenebilir.
- Bozuk sohbet dosyası açılmaya çalışılırsa uyarı verilir.

## Sınıf Yapısı

| Sınıf | Sorumluluğu |
|---|---|
| `ChatServisi` | Ollama'ya POST isteği, JSON gövde, akışlı cevap okuma, model listesi, hataları anlaşılır mesajlara çevirme |
| `ChatMessage` | Tek bir mesaj: rol (`system` / `user` / `assistant`), içerik, zaman |
| `Conversation` | Konuşma geçmişi (`List<ChatMessage>`), rol değiştirme, `.json`/`.txt` kaydetme ve okuma |
| `BotRole` | Hazır bot rolleri ve sistem talimatları |
| `ChatException` | Kullanıcıya gösterilecek mesajı taşıyan hata |
| `PinkBackground` | Pencerenin desenli arka planını kodla çizer |
| `MainForm` | Arayüz ve kullanıcı etkileşimi |

## Ekran Görüntüleri

**Bot önceki mesajı hatırlıyor (bağlam)**

![Bağlam](screenshots/baglam.png)

**Ollama kapalıyken hata mesajı (uygulama çökmez)**

![Bağlantı hatası](screenshots/baglanti-hatasi.png)

## Bilinen Sınırlamalar / Geliştirme Notları

- Ollama'nın bilgisayarda kurulu ve açık olması gerekir. Model dosyası büyüktür (~6,6 GB) ve cevap hızı bilgisayarın donanımına bağlıdır; ilk cevap, model belleğe yüklenirken gecikebilir.
- Konuşma uzadıkça her istekte gönderilen geçmiş büyür; çok uzun sohbetlerde model eski mesajları unutabilir (bağlam penceresi sınırı).
- Model yanlış veya uydurma bilgi verebilir; önemli bilgiler doğrulanmalıdır.
- Markdown biçimlendirmesi basittir (başlık, kalın, madde); tablo ve kod blokları düz metin görünür.
- Uygulama yalnızca yasal ve eğitsel amaçla kullanılmalıdır.
- Geliştirme fikirleri: bulut API desteği (anahtar yerel ayar dosyasından), konuşmayı otomatik kaydetme, sesli giriş.

## Öğrenci

- **Ad Soyad:** Sümeyra Adıyaman
- **Öğrenci No:** 250541012
