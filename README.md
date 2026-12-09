# CODEGA VPN

CODEGA VPN, Windows 10 ve 11 x64 için ücretsiz ve hesapsız bir yerel web erişimi uygulamasıdır. Cihazınızdaki Shroudly motorunu başlatır ve Microsoft Edge veya Google Chrome’u ayrı bir yerel tarayıcı profiliyle açar.

## Kullanım

1. Paketi açıp CODEGA-VPN.exe dosyasını çalıştırın.
2. **Tarayıcıyı aç** düğmesini seçin ve site adresini açılan pencerede yazın.
3. Yerel motoru durdurmak için CODEGA VPN uygulamasını kapatın. CODEGA’dan açılan tarayıcı pencerelerini de kapatın.

Yerel motor tarayıcı trafiğini cihazda işler ve bağlantıyı mevcut internet hattından doğrudan kurar. Sunucu, kullanıcı adı veya parola girilmez. Sistem proxy ayarları ve normal tarayıcı profili etkilenmez. Diğer uygulamaların trafiği bu oturumun dışında kalır. Motor, ad çözümlemesinde bağımsız genel DNS çözücülerinden yararlanabilir.

Yerel işleme bazı DNS ve bağlantı filtrelerinde işe yarayabilir. Trafik uzak bir VPN çıkışına taşınmadığı için çıkış IP’niz değişmez. Hedef IP düzeyindeki engelleri veya sitenin kendi erişim kurallarını bu yöntemle aşmak garanti edilemez.

## Derleme ve güncellemeler

Windows üzerinde .NET 8 SDK ile derleyin.

    dotnet publish .\CodegaVpn.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o .\dist

Uygulama açılırken ve açık kaldığı sürece 30 dakikada bir GitHub’daki kararlı sürümü kontrol eder. Yeni Windows x64 paketi bulunduğunda uygulama ön planda bir açılır pencere gösterir. Arka planda veya simge durumundaysa Windows bildirimini gösterir ve pencereye döndüğünüzde duyuruyu açar. Sürüm durumunu istediğiniz zaman **Güncellemeleri denetle** düğmesinden kontrol edebilirsiniz.

## Ağ motoru

Motor, [Shroudly kaynak kodunun sabit bir sürümünden](https://github.com/umutxyp/Shroudly/tree/8f3a56ee8da411e390b7b6b0d302e4ea8be25e91) Windows x64 için derlendi. Motorun kaynak sürümü, derleme komutu ve lisansı [Engine klasöründe](Engine) belgelenmiştir.
