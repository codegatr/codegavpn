# CODEGA geri bildirimini DirectAdmin’e kurma

Gerekenler PHP 8.2 veya daha yeni bir sürüm, OpenSSL uzantısı, HTTPS sertifikası ve sunucudan smtp.gmail.com TCP 587 çıkışıdır. Bu paket PHP üzerinde çalışır ve ayrı bir ASP.NET süreci gerektirmez.

1. DirectAdmin’de vpn.codega.tr için gerçek belge kökünü kontrol edin. ZIP içindeki **public/feedback.php** dosyasını bu köke yükleyin.
2. **codega-feedback-private** klasörünü web kökünün dışında tutun. PHP önce alan adı klasöründe public_html ile aynı seviyedeki özel klasörü, ardından hesabın ana dizinindeki özel klasörü arar. Mevcut kurulumda yalnızca public/feedback.php dosyasını yenileyebilirsiniz. Özel bir yol için PHP ortamına CODEGA_FEEDBACK_PRIVATE_DIR değerini tanımlayın.
3. Özel klasörde **config.example.php** dosyasından **config.php** oluşturun. Göndericiyi donusyapmayin@gmail.com, alıcıyı info@codega.com.tr olarak girin. Yeni Gmail uygulama şifresini yalnızca bu sunucu dosyasına girin. Klasörü 700, config.php dosyasını 600 izinli yapın ve PHP’nin hesabınızın kullanıcısı olarak çalıştığını doğrulayın.
4. Alan adının DNS kaydını DirectAdmin sunucusuna yöneltin ve geçerli HTTPS sertifikası kurun. https://vpn.codega.tr/feedback.php?status=1 adresi yapılandırma hazırsa 204 döndürür. Bu kontrol şifrenin Gmail tarafından kabul edildiğini sınamaz. Ardından önizleme istemcisinden bir test geri bildirimi gönderin.

Asıl gönderim HTTPS POST ile /feedback.php adresine yapılır. PHP servisi yalnızca beklendiği biçimdeki geri bildirimleri kabul eder ve posta sunucusu şifresini yanıtlarda göstermez. E-posta adresleri sunucu yapılandırmasından alınır. Doğrudan gönderim hazır olmadığı sürece Windows formunda e-posta taslağı ve kopyalama seçenekleri kullanılabilir.

Dağıtım ZIP’i değiştirilmemiş PHPMailer v7.5.0 kaynak dosyalarını ve LGPL lisans bildirimini içerir. [PHPMailer sürümü](https://github.com/PHPMailer/PHPMailer/releases/tag/v7.5.0) · [DirectAdmin PHP seçenekleri](https://docs.directadmin.com/webservices/php/multiple-php.html)
