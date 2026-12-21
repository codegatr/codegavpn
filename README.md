# CODEGA VPN

CODEGA VPN, Windows x64 için ücretsiz ve hesapsız yerel erişim uygulamasıdır. Sistem genelinde erişim modu, Windows’ta geçici bir sanal ağ bağdaştırıcısı açar. Tarayıcıya proxy ayarı girmeyen Windows uygulamalarının internet trafiği de bağdaştırıcıya yönlendirilir.

## Windows paketleri

- **Kurulum EXE’si** uygulamayı Windows kullanıcınızın programlar klasörüne kurar, Başlat menüsüne ekler ve Windows Ayarları’ndan kaldırma seçeneği sunar. Kurulumda masaüstü kısayolu isteğe bağlıdır.
- **Taşınabilir ZIP** dosyalarını bir klasöre çıkarıp CODEGA-VPN.exe’yi açın. Taşınabilir ve kurulum paketleri aynı uygulamayı içerir.
- Kurulum için yönetici onayı gerekmez. Sistem genelinde ağ bağdaştırıcısını başlattığınızda Windows onay ister.

## Sistem genelinde erişim

1. Paketi açıp CODEGA-VPN.exe dosyasını çalıştırın.
2. **Sistem genelinde başlat** düğmesini seçin ve Windows’un yönetici onayını verin.
3. Normal tarayıcınızı veya diğer Windows uygulamalarını kullanın.
4. Kapatmak için **Sistem genelini durdur** düğmesine basın veya bildirim alanından **Çıkış** seçeneğini seçin.

Hizmet için kullanıcı adı, parola veya uzak VPN sunucusu gerekmez. İnternet çıkışı kendi bağlantınızdır ve dış IP’niz değişmez. Sistem genelinde erişim yeni kurulumda şifreli DNS ve Discord'a özel web işleme kullanır. Diğer trafik doğrudan yönlendirilir. Genel web işleme açıldığında seçilen uygulamaların 80 ve 443 numaralı TCP portları yerel Shroudly motorundan geçer. IP adresine dayalı engeller veya sitelerin kendi erişim kuralları devam edebilir.

CODEGA, sistem genelinde bağlantıyı açmadan önce ve bağlantı açıkken Microsoft ve Cloudflare için kısa HTTPS erişim denetimleri yapar. Art arda iki denetim de her iki hedefte başarısız olursa sanal bağdaştırıcıyı kapatır.
Windows ağ motoru beklenmedik şekilde kapandığında CODEGA bunu algılar, oturumu kapatır ve normal internet erişimini yeniden denetler.

**Tarayıcıyı aç** düğmesi ayrı bir Edge veya Chrome oturumunu yönetici onayı olmadan başlatır.

## Bağlantı ayarları

- **Şifreli DNS ve otomatik yedek** web işlemeden bağımsız açılır. Yeni kurulumlarda Google ve Cloudflare HTTPS çözümleyicileri otomatik olarak denenir. Google, Cloudflare, Quad9 ve AdGuard ayrı ayrı seçilebilir. Filtrelerin geçerli yanıtları aynen iletilir. DNS ayarı sistem genelinde CODEGA oturumu açıkken uygulanır.
- **Discord'a özel web erişimi** yeni kurulumda açıktır. Discord masaüstü uygulamasının TCP 80 ve 443 bağlantıları yerel motordan geçer. Geniş kapsamlı web işleme kapalıyken diğer uygulamalar doğrudan bağlanır.
- **Uygulama yönlendirmesi** iki liste sunar. Tüm uygulamalar modunda listedeki .exe dosyaları doğrudan bağlanır. Yalnızca listedeki uygulamalar modunda TCP 80 ve 443 için CODEGA işlemesi seçili .exe dosyalarına uygulanır. DNS ayarı ayrı çalışır.
- **Web işleme ve şifreli DNS** isteğe bağlıdır. Bu seçeneği açtığınızda uygulama istisnaları ve DNS profili kullanılabilir. Önceki sürümlerin DNS ve uygulama listeleri korunur.
- Yönlendirme listesine dosya seçerek veya **Çalışan uygulamadan seç** ile program ekleyebilirsiniz. Ayarlar Windows kullanıcısı bazında saklanır. Aktif bağlantıda yeni ayarları kullanmak için **Yeniden bağlan ve uygula** seçeneğini seçin.

[Yaygın VPN ürünleri ve 1.5.0 tasarım kararları](docs/vpn-kuresel-karsilastirma.md)

## Post-kuantum DNS ve bağlantı tanılaması

**Post-kuantum DNS** isteğe bağlıdır ve bir sonraki sistem bağlantısında uygulanır. CODEGA tarafından işlenen DNS sorguları Cloudflare çözümleyicisine TLS 1.3 ve hibrit X25519MLKEM768 ile gider. Bu profilde klasik TLS anahtar anlaşmasına geri dönüş yapılmaz. Kapsam CODEGA DNS trafiğidir. Ağ trafiği mevcut hattınızdan çıkar ve kendi DNS yöntemini kullanan uygulamalar ayrı çözümleyicilerle çalışabilir. [Cloudflare post-kuantum belgeleri](https://developers.cloudflare.com/ssl/post-quantum-cryptography/)

**Bağlantı tanılaması** genel internet erişimini, Discord web uygulamasını, HTTP API'yi, Windows x64 güncelleme sunucusunu, Discord ağ geçidini ve CODEGA sürüm sunucusunu ayrı ayrı denetler. Yanıt sürelerini ve bağlantı hatalarını gösterir. **Sonucu kopyala** seçeneği tanılamayı panoya alır. Testler mevcut Windows bağlantısını kullanır ve hesap bilgisi göndermez. Discord girişi ve ses bağlantısı ayrı aşamalardır. **Discord web uygulamasını aç** seçeneği web uygulamasını yerel motoru kullanan ayrı bir tarayıcı oturumunda açar.

**Discord masaüstünü onar** seçeneği ana ekranda yer alır. Güncelleme bildirimi ve paket sunucusu denenir. Yerel motor başarısız olursa Google ve Cloudflare şifreli DNS üzerinden TLS 1.3 bağlantısı denenir. Kullanıcı onayından sonra Discord yeniden başlatılır ve gerçek güncelleme istekleri ekranda sayılır. Onarım kapatıldığında veya CODEGA normal şekilde sonlandırıldığında CODEGA'nın eklediği güncelleme adresi kaldırılır. [Shroudly Discord güncelleme yöntemi](https://github.com/umutxyp/Shroudly#discord-app-mode)

**Cloudflare WARP** Windows'ta kurulu resmi istemci üzerinden yönetilebilir. WARP bağlantısı ayrı düğmeyle açılır ve kapatılır. İlk kurulum veya kayıt işlemleri resmi Cloudflare istemcisinde tamamlanır. CODEGA yerel sistem bağlantısı ve WARP çakıştığında CODEGA bağlantısı kapatılır. [Cloudflare Windows istemcisi](https://developers.cloudflare.com/warp-client/get-started/windows/)

## Oturum trafiği

Ana ekrandaki **İndirme**, **Yükleme** ve **Toplam** sayaçları iki saniyede bir yenilenir. Sistem genelinde erişimde sayılar CODEGA VPN sanal bağdaştırıcısını, ayrı tarayıcı oturumunda ise yerel motoru ölçer. İndirme ve yükleme hızı iki ölçüm arasındaki değişimden hesaplanır ve oturum süresi trafik kartında görünür. Bir toplamın üzerinde fareyle beklediğinizde tam bayt değeri görünür. Yeni sistem oturumunda sayaçlar sıfırlanır. Bağlantı sona erdiğinde son okunan değerler ekranda kalır.

## Arka plan ve bildirim alanı

Pencereyi küçülttüğünüzde veya kapatma düğmesine bastığınızda CODEGA VPN bildirim alanına gider. Açık bağlantılar ve güncelleme denetimi çalışmaya devam eder. Bildirim alanındaki CODEGA VPN simgesine çift tıklayarak veya programı Başlat menüsünden tekrar açarak pencereye dönebilirsiniz. Programı ve yerel ağ motorunu tamamen kapatmak için simgenin sağ tık menüsündeki **Çıkış** seçeneğini kullanın.

Güncelleme denetimi sırasında üstte bir ilerleme animasyonu görünür. Yeni sürüm bulunursa uygulama öndeyken açılır pencere, arka plandayken Windows bildirimi gösterilir.

## Derleme ve güncellemeler

Her iki dağıtım paketini tek derlemeden üretmek için Windows üzerinde PowerShell 7, .NET 8 SDK ve NSIS kullanın.

    .\Installer\Build-WindowsPackages.ps1 -Release 1.5.7 -MakeNsis makensis.exe

Ana ekranda kurulu sürüm numarası görünür. Uygulama açılışta ve açıkken her 30 dakikada bir yayımlanan güncellemeleri denetler. Kararlı paketler kararlı sürümleri, önizleme paketleri ise daha yeni önizlemeleri ve kararlı sürümleri denetler. Uygulama öndeyken açılır pencere, arka planda veya simge durumundayken Windows bildirimi gösterir. Sürüm durumunu **Güncellemeleri denetle** düğmesiyle istediğiniz zaman kontrol edebilirsiniz. Uygun güncelleme paketi uygulama içinde indirilir ve GitHub sürüm kaydındaki SHA-256 ile doğrulanır. **Güncelle ve yeniden başlat** seçeneği kurulu veya taşınabilir kopyayı bulunduğu klasörde günceller. Onaydan sonra uygulama ve açık bağlantıları kapanır, kurulum tamamlanınca uygulama yeniden açılır.

## CODEGA güncelleme kanalı

Yeni sürüm bildirimi indirme başlamadan gösterilir. Geçici sunucu ve bağlantı hatalarında indirme bir kez daha denenir. İndirme tamamlanamazsa **Yeniden dene** düğmesi ve **Sürüm sayfası** bağlantısı kullanılabilir.

Kararlı sürümler önce CODEGA alan adındaki imzalı bildirimi denetler. Geçerli bir güncelleme bulunamadığında GitHub kullanılır. CODEGA bildiriminin imzası uygulamaya gömülü açık anahtarla doğrulanır. Kurulum dosyasının boyutu ve SHA-256 özeti imzalı bildirimle eşleşmelidir.

Çevrimdışı kullanım için imzalı JSON ve onunla eşleşen kurulum EXE’sini aynı klasöre koyun. **Bağlantı tanılaması → Yerel paketten güncelle** seçeneğini açıp JSON dosyasını seçin. Doğrulama başarılı olduğunda **Güncelle ve yeniden başlat** görünür.

Ayna kurulumu için stable.json ve imzaladığınız CODEGA-VPN kurulum dosyasını https://vpn.codega.com.tr/updates/ altında yayımlayın. Kurulum dosyasını önce yükleyin ve stable.json dosyasını son adımda değiştirin.

    .\Installer\Sign-UpdateManifest.ps1 -Release 1.5.1 -Installer .\dist\CODEGA-VPN-1.4.9-Setup-win-x64.exe -Output .\dist\CODEGA-VPN-1.4.9-Signed-Update.json

İmza aracı Windows kullanıcısının DPAPI ile korunmuş anahtarını kullanır. Özel anahtar kaynak depoya ve web alanına kopyalanmaz. İmza anahtarına erişimin Windows kullanıcı profiliyle birlikte yedeklenmesi gerekir.

## Geri bildirim

Bildirim alanındaki **Geri bildirim gönder** menüsüyle veya **Bağlantı tanılaması** bölümünden formu açabilirsiniz. **E-posta taslağını aç** alıcıyı, konuyu ve mesajı posta uygulamasına aktarır. **Metni kopyala** seçeneği posta uygulaması tanımlı olmadığında da çalışır. [CODEGA geri bildirim servisi](FeedbackServer/README.md) etkin olduğunda uygulama içinden gönderim de açılır. [DirectAdmin için PHP kurulumu](FeedbackDirectAdmin/README.md) vpn.codega.tr adresini destekler.

## Ağ bileşenleri

[Shroudly ve sing-box kaynakları, sabit sürümleri ve lisans bilgileri](Engine) dağıtımda kullanılan bağımlılıkları belgeler.
