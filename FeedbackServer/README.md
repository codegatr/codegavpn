# CODEGA geri bildirim servisi

Windows istemcisindeki **Geri bildirim gönder**, https://vpn.codega.com.tr/api/feedback adresine yalnızca kullanıcının gönderdiği kategori ve metni, ayrıca CODEGA sürümünü iletir. Uygulama günlükleri, IP adresi alanı, kullanıcı adı, cihaz kimliği ve SMTP bilgileri istek gövdesinde bulunmaz. HTTPS sunucusu gelen isteklerin IP adresini bağlantı ve hız sınırı için görür. Uygulama mesajı diske yazmaz veya kullanıcı onayı olmadan göndermez.

## Sunucuda çalıştırma

ASP.NET Core .NET 8 servisini yayımlayın. Örnek Linux komutu:

    dotnet publish FeedbackServer/Codega.FeedbackServer.csproj -c Release -r linux-x64 --self-contained true -o ./feedback-publish

Servis varsayılan olarak yalnızca 127.0.0.1:5077 adresinde dinler. Var olan HTTPS sanal sunucusunda /api/feedback ve /api/feedback/status yollarını aktarın. Örnek Nginx yapılandırması:

    location /api/feedback {
        client_max_body_size 24k;
        proxy_pass http://127.0.0.1:5077;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_read_timeout 23s;
    }

Proxy, istemcinin gönderdiği X-Forwarded-For yerine kendi gördüğü adresi yazar. Servis bir adet yönlendirilmiş adresi yalnızca varsayılan güvenilir yerel proxylerden kabul eder. Doğrudan 5077 portunu internete açmayın.

Servis sürecinin gizli yapılandırmasına Feedback__Sender ve Feedback__Recipient değerlerini ekleyin. Gmail uygulama şifresini hosting panelindeki gizli Feedback__AppPassword değişkenine girin veya systemd LoadCredential ile gmail-app-password isimli dosyayı sağlayın. Üretim şifresini kaynak depoya, EXE’ye veya web dizinine koymayın. Gmail hesabında iki adımlı doğrulama açık olmalıdır.

GET /api/feedback/status, sunucu yapılandırması hazır olduğunda 204 döndürür. Bu uç Gmail oturumunu sınamaz. CODEGA formundaki e-posta taslağı ve kopyalama seçenekleri sunucu olmadan da çalışır.

Servis SMTP için smtp.gmail.com:587 ve zorunlu STARTTLS kullanır. Alıcı ve gönderen yalnızca sunucudan alınır. Başarılı HTTP 204, SMTP’nin hedef alıcıyı kabul ettiğini gösterir. Eksik yapılandırma 503 döndürür. İstek boyutu 24 KiB, mesaj uzunluğu 2.000 karakter, istek sınırı IP başına 10 dakikada 6 ve posta kutusu genelinde saatte 45’tir. SMTP hatalarında kullanıcıya kimlik bilgisi veya sunucu hata metni dönülmez.

[Google uygulama şifreleri](https://support.google.com/accounts/answer/185833) · [MailKit](https://www.nuget.org/packages/MailKit/)
