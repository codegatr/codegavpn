# CODEGA VPN

CODEGA VPN, Windows x64 için ücretsiz ve hesapsız yerel erişim uygulamasıdır. Sistem genelinde erişim modu, Windows’ta geçici bir sanal ağ bağdaştırıcısı açar. Tarayıcıya proxy ayarı girmeyen Windows uygulamalarının internet trafiği de bağdaştırıcıya yönlendirilir.

## Sistem genelinde erişim

1. Paketi açıp CODEGA-VPN.exe dosyasını çalıştırın.
2. **Sistem genelinde başlat** düğmesini seçin ve Windows’un yönetici onayını verin.
3. Normal tarayıcınızı veya diğer Windows uygulamalarını kullanın.
4. Kapatmak için **Sistem genelini durdur** düğmesine basın veya CODEGA VPN’den çıkın.

Hizmet için kullanıcı adı, parola veya uzak VPN sunucusu gerekmez. İnternet çıkışı kendi bağlantınızdır ve dış IP’niz değişmez. TCP trafiğini yerel Shroudly motoru işler. UDP ve ICMP mevcut internet bağlantısına yönlendirilir. IP adresine dayalı engeller veya sitelerin kendi erişim kuralları devam edebilir.

**Tarayıcıyı aç** düğmesi ayrı bir Edge veya Chrome oturumunu yönetici onayı olmadan başlatır.

## Derleme ve güncellemeler

Windows üzerinde .NET 8 SDK ile derleyin.

    .\Engine\Get-NetworkEngine.ps1
    dotnet publish .\CodegaVpn.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o .\dist

Uygulama açılışta ve açıkken her 30 dakikada bir GitHub’daki kararlı sürümü denetler. Uygulama öndeyken açılır pencere, arka planda veya simge durumundayken Windows bildirimi gösterir. Sürüm durumunu **Güncellemeleri denetle** düğmesiyle istediğiniz zaman kontrol edebilirsiniz.

## Ağ bileşenleri

[Shroudly ve sing-box kaynakları, sabit sürümleri ve lisans bilgileri](Engine) dağıtımda kullanılan bağımlılıkları belgeler.
