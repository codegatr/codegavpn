# CODEGA VPN

CODEGA VPN, Windows 10 ve 11 için ücretsiz, Türkçe bir VPN istemcisidir. Ücretsiz trafik tüneli için Cloudflare WARP’ı, özel profiller için Windows’un yerleşik VPN altyapısını kullanır.

## Başlarken

1. Windows x64 üzerinde `CODEGA-VPN.exe` dosyasını açın.
2. Cloudflare WARP kurulu değilse **WARP kurulumunu aç** düğmesiyle resmi Windows kurulum sayfasına gidin. Kurulumdan sonra WARP’ı ilk kez açın ve ekrandaki adımları tamamlayın.
3. CODEGA VPN’de **VPN’e bağlan** düğmesine basın. Düğme gerektiğinde WARP’ı yalnızca DNS modundan trafik tüneli moduna alır. Ücretsiz bağlantı için sunucu adresi veya ödeme bilgisi girmeniz gerekmez.
4. **Bağlantıyı kes** düğmesi WARP bağlantısını kapatır. WARP çıkış noktasını otomatik seçer.

**Opera VPN’i aç** düğmesi kurulu Opera’nın ayarlarını veya Opera’nın resmi yardım sayfasını açar. Opera’nın ücretsiz VPN’i açıkken koruma Opera tarayıcısındaki trafikle sınırlıdır.

## Windows VPN profilleri

1. Windows x64 üzerinde `CODEGA-VPN.exe` dosyasını açın.
2. VPN profilleri menüsünden bir Windows profili seçin. Yeni bağlantı için **Profil ekle** düğmesini kullanıp sunucunuzun alan adını veya IP adresini girin.
3. **Bağlan** düğmesine basın. Sunucunuz gerektiriyorsa kimlik bilgilerini Windows’un bağlantı penceresine girin.
4. **Bağlantıyı kes** düğmesiyle seçili tüneli kapatın. Profil düzenleme, silme ve kuruluşunuzun özel EAP ayarları için **Windows VPN ayarları** düğmesini kullanın.

Yeni profiller kişisel IKEv2/EAP profili olarak açılır ve şifreleme gerektirir. **Yalnızca VPN rotalarını tünelle** seçeneği bölünmüş tüneli etkinleştirir. Bu modda gerekli kurumsal rotaları Windows’ta tanımlamanız gerekir. Uygulama parola almaz veya saklamaz. Uygulamayı kapatınca Windows mevcut tüneli açık tutar.

Özel IKEv2 bağlantısında sunucu adresini, sertifika ve kimlik doğrulama gereksinimlerini kuruluşunuz sağlar.

## Güncellemeler

CODEGA VPN açılırken ve açık kaldığı sürece 30 dakikada bir GitHub’daki kararlı sürümü kontrol eder. Yeni bir Windows x64 paketi yayımlandığında uygulamanın üst bölümünde güncelleme baloncuğu görünür. Uygulama arka plandaysa Windows bildirim alanında da uyarı gösterilir. **Sürümü aç** düğmesi GitHub indirme sayfasını açar. İndirdiğiniz ZIP paketini açıp uygulamayı kapattıktan sonra eski EXE dosyasını yenisiyle değiştirin.

## Windows x64 paketi

Windows üzerinde .NET 8 SDK ile derleyin.

```powershell
dotnet publish .\CodegaVpn.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o .\dist
Get-FileHash -Algorithm SHA256 .\dist\CODEGA-VPN.exe
```

Çıktı taşınabilir bir EXE’dir ve .NET çalışma zamanı pakete dahildir.

Yeni bir sürüm yayımlarken proje sürümünü yükseltin. GitHub Releases etiketini `v1.2.3`, Windows x64 ZIP dosyasını `CODEGA-VPN-1.2.3-win-x64.zip` biçiminde adlandırın. ZIP’e EXE’yi, SHA-256 özetini ve çalışma zamanı lisans belgelerini ekleyin.

## Teknik inceleme

Mimari kararlar ve incelenen Shroudly bileşenleri [Shroudly incelemesinde](docs/shroudly-incelemesi.md) yer alır.
Opera ve diğer ücretsiz seçeneklerin kapsamı [sağlayıcı incelemesinde](docs/ucretsiz-vpn-incelemesi.md) yer alır.
