# Windows VPN uygulamalarının özellik karşılaştırması

9 Aralık 2026 tarihinde incelenen resmi kaynaklar ve CODEGA VPN 1.4.0 için alınan kararlar.

| Ürün | İncelenen Windows özellikleri | CODEGA VPN’deki karşılığı |
| --- | --- | --- |
| Hotspot Shield | Smart VPN ile uygulama ve site istisnaları, bağlantı bildirimleri ve uzak tünel kesintisinde Kill Switch sunuyor. [Uygulama ayarları](https://support.hotspotshield.com/en/general/announcements/hotspot-shield-app-features-and-settings) · [Kill Switch](https://support.hotspotshield.com/en/getting-started/hotspot-shield-for-windows/what-is-the-kill-switch-in-hotspot-shield-for-windows) | Windows uygulamalarına doğrudan bağlantı seçeneği. |
| Amnezia VPN | Windows’ta yürütülebilir dosyaya göre tünel istisnası ve IP aralıklarına göre yönlendirme sunuyor. Kendi barındırılan hizmet için sunucu kurulumu gerektiriyor. [Bölünmüş tünel](https://docs.amnezia.org/documentation/instructions/vpn-split-tunneling/) · [Sunucu kurulumu](https://docs.amnezia.org/documentation/instructions/install-vpn-on-server/) | Tam dosya yoluna göre yerel TCP işlemesini atlama. |
| AdGuard VPN | Windows istemcisinde bağlantı istisnaları, DNS seçimi ve istatistikler bulunuyor. AdGuard DNS ayrı bir herkese açık hizmet. [Windows istemcisi](https://adguard-vpn.com/kb/tr/adguard-vpn-for-windows/) · [DNS sağlayıcıları](https://adguard-dns.io/kb/general/dns-providers/) | İsteğe bağlı AdGuard DNS profili ve bağlantı istatistikleri. |
| RUsolv | Telegram kanalı üzerinden abonelik bağlantısı veriyor. Windows üçüncü taraf istemcisiyle bağlanıyor, ücretsiz planı cihaz ve veri limitleri içeriyor. [Hizmet ve planlar](https://rusolv.com/) | CODEGA’da tek uygulamadan, abonelik bağlantısı gerekmeden kurulum ve bağlantı. |
| Proton VPN | Windows uygulama ve IP istisnaları ücretli plan kapsamında. Ayrı Kill Switch seçenekleri uzak sunucu bağlantısını esas alıyor. [Bölünmüş tünel](https://protonvpn.com/support/protonvpn-split-tunneling) · [Kill Switch](https://protonvpn.com/support/advanced-kill-switch) | Uygulama istisnaları ücretsiz olarak seçilebiliyor. |
| Mullvad | Windows uygulama istisnalarını ve DNS filtreleme seçeneklerini belgeliyor. [Bölünmüş tünel](https://mullvad.net/en/help/split-tunneling-with-the-mullvad-app) · [DNS seçenekleri](https://mullvad.net/en/help/how-use-mullvad-cli) | Uygulama istisnaları ve DNS seçimi aynı ayar panelinde. |

CODEGA VPN’in Windows bağdaştırıcısı trafiği mevcut internet hattına yönlendirir. Bu modelde dış IP ve çıkış ülkesi internet sağlayıcınıza bağlıdır. Uzak tünel kesildiğinde bağlantıyı engelleyen Kill Switch’in amacı uzak sunucu üzerinden çıkışın zorunlu olduğu bir model için geçerlidir.

Standart Cloudflare profili korunur. Quad9 profilinde zararlı alan adı filtresi, AdGuard DNS profilinde reklam ve izleyici filtresi kullanılır. Bu profiller, Windows DNS sorguları için seçilen herkese açık çözümleyiciyi değiştirir. DNS dışında uzak VPN hizmeti kullanılmaz. [Quad9 hizmetleri](https://docs.quad9.net/services/) · [AdGuard DNS uç noktaları](https://adguard-dns.io/kb/general/dns-providers/)

[Türkiye ve dünyada ücretsiz planlar ile Opera karşılaştırması](ucretsiz-vpn-incelemesi.md)
