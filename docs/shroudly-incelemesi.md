# Shroudly kaynak incelemesi

İnceleme temeli [Shroudly 2.6.98, 8f3a56e](https://github.com/umutxyp/Shroudly/tree/8f3a56ee8da411e390b7b6b0d302e4ea8be25e91). İnceleme kaynak mimarisini, ağ ve yetki sınırlarını, bağımlılıkları ve Windows dağıtımını kapsar.

| Alan | Gözlem |
| --- | --- |
| Masaüstü | `app/`, `components/` ve `locales/` Next.js ekranlarını ve çevirileri içeriyor. `electron/` masaüstü servislerini, `tauri/` yeni masaüstü kabuğunu barındırıyor. |
| Ağ motoru | `core/` C tabanlı bağlantı motoru ve testlerini içeriyor. Windows’un varsayılan akışında yerel proxy ve kullanıcı bazında PAC devreye giriyor. `system-proxy.js` ve watchdog proxy ayarını kapatma veya çökme sonrasında geri yüklemeyi yönetiyor. |
| Yetkili işlemler | `electron/advanced-mode.js` ve `scripts/fetch-windivert.js` Windows gelişmiş modunun WinDivert ve yükseltilmiş erişim gereksinimlerini gösteriyor. |
| Mobil ve TV | `android/` ve `apple/` yerel ağ tüneli ile platforma özgü arayüz, yaşam döngüsü ve mağaza yapılandırmalarını içeriyor. |
| Uzak servisler | `electron/remote-config.js` imzalı yapılandırmayı doğruluyor. `electron/updater.js` Shroudly sürüm kanallarını, `electron/report.js` rapor servisini tanımlıyor. `server/stats/` ve `snowflake-proxy/` ayrı çalışma bileşenleri. |
| Derleme ve test | `package-lock.json` masaüstü JavaScript bağımlılıklarını sabitliyor. GitHub iş akışları Electron/Tauri paketlerini, motor derlemesini ve çeşitli ağ/kurulum testlerini yürütüyor. |
| Lisans | Shroudly’nin kök lisansı MIT. CODEGA VPN’in uygulama kodu WPF ve Windows VPN API’leriyle bağımsız olarak yazıldı. |

Shroudly, varsayılan akışında uygun trafiği yerel olarak işler. CODEGA VPN’in kullanım senaryosu, kullanıcının belirlediği bir uzak VPN sunucusuna şifreli tünel kurmayı gerektiriyor. Windows VPN profilleri için `VpnClient`, bağlantı penceresi ve etkin bağlantıları yönetmek için RAS kullanılıyor. Kullanıcı kimlik bilgilerini Windows arayüzüne giriyor. Yeni profilde IKEv2 ve zorunlu şifreleme kullanılıyor. Gelişmiş ve kuruma özel kimlik doğrulama ayarlarının yönetimi Windows’a bırakıldı.

Shroudly’nin platform paketleri kaynak üzerinden incelendi. CODEGA VPN doğrulaması Windows x64 paketini ve istemci akışlarını kapsar.
