# Yaygın VPN istemcileri ve CODEGA 1.5.0

10 Aralık 2026 tarihinde resmi ürün belgeleri üzerinden yapılan Windows odaklı karşılaştırma. Örneklem ticari VPN’leri, kendi ağ geçidini barındıran çözümleri ve yerel erişim araçlarını kapsar.

| Ürün | İncelenen özellik | CODEGA için karşılığı |
| --- | --- | --- |
| Proton VPN | Windows’ta uygulama ve IP adreslerini dahil etme ya da hariç tutma | İki yönlü uygulama seçimi. [Proton](https://protonvpn.com/support/protonvpn-split-tunneling) |
| Surfshark | Bypasser ile uygulama dahil etme veya hariç tutma | Seçilen uygulamalara yerel web işlemesi. [Surfshark](https://support.surfshark.com/hc/en-us/articles/360017349293-How-to-use-Surfshark-Bypasser-on-Windows) |
| Windscribe | Dahil etme, hariç tutma ve sistem genelinde DNS profili | Uygulama listesinden bağımsız DNS ayarı. [Windscribe](https://windscribe.com/features/split-tunneling) |
| NordVPN | Windows’ta uygulama istisnaları ve tünel için Kill Switch | Yerel TCP işleme istisnaları. [NordVPN](https://support.nordvpn.com/hc/en-us/articles/19618692366865-What-is-Split-Tunneling-and-how-to-use-it-with-NordVPN) |
| ExpressVPN | Masaüstünde uygulama tabanlı bölünmüş tünel | Yürütülebilir dosya yoluna göre yönlendirme. [ExpressVPN](https://www.expressvpn.com/support/knowledge-hub/split-tunneling-desktop/) |
| Mullvad | Windows’ta uygulama istisnaları | Sorunlu uygulamayı yerel işleme dışında bırakma. [Mullvad](https://mullvad.net/en/help/split-tunneling-with-the-mullvad-app) |
| Hotspot Shield | Smart VPN ile seçmeli yönlendirme ve tünel kopması yönetimi | Sistem geneli bağlantı sırasında uygulama seçme. [Hotspot Shield](https://support.hotspotshield.com/en/general/announcements/hotspot-shield-app-features-and-settings) |
| AdGuard VPN | Windows’ta uygulama istisnaları ve yerel istatistikler | Oturum trafiği ve ayrı AdGuard DNS profili. [AdGuard VPN](https://adguard-vpn.com/kb/tr/adguard-vpn-for-windows/) |
| Cloudflare One | IP veya alan adı listesi ve MASQUE ile uzak çıkış | CODEGA’nın post-kuantum profili DNS bağlantısına uygulanır. [Yönlendirme](https://developers.cloudflare.com/cloudflare-one/team-and-resources/devices/cloudflare-one-client/configure/route-traffic/split-tunnels/) · [Post-kuantum tünel](https://developers.cloudflare.com/use-cases/solutions/protect-traffic-post-quantum-encryption/) |
| Amnezia VPN | Kendi sunucusunu barındırma ve Windows uygulama istisnaları | Yürütülebilir dosyaya göre istisna. Sunucu modeli ayrı altyapı gerektirir. [Seçmeli yönlendirme](https://docs.amnezia.org/documentation/instructions/vpn-split-tunneling/) · [Sunucu kurulumu](https://docs.amnezia.org/documentation/instructions/install-vpn-on-server/) |
| Tailscale | Kullanıcının seçtiği bir çıkış düğümü | Kullanıcının denetlediği uzak internet çıkışı için mimari örnek. [Tailscale](https://tailscale.com/docs/features/exit-nodes) |
| Shroudly | Yerel erişim motoru ve Discord güncelleyicisi için ayrı mod | CODEGA yerel motoru kullanır ve Discord erişimini tanılar. [Shroudly](https://github.com/umutxyp/Shroudly#discord-app-mode) |

WireGuard, OpenVPN ve MASQUE uzak bir eşe veya ağ geçidine bağlanabilir. Başka bir internet çıkışı için trafiği alacak ikinci bir uç gerekir. CODEGA’nın yerel modunda dış IP kullanıcının kendi internet bağlantısından gelir. [WireGuard](https://www.wireguard.com/protocol/) · [OpenVPN](https://openvpn.net/as-docs/faq-udp-and-tcp/) · [Cloudflare One protokolleri](https://developers.cloudflare.com/cloudflare-one/team-and-resources/devices/cloudflare-one-client/configure/settings/)

## 1.5.0 uygulama kararı

- **Tüm uygulamalar, listedekiler hariç** mevcut istisna listesini kullanır.
- **Yalnızca listedeki uygulamalar** bağımsız bir liste kullanır. Eşleşen Windows yürütülebilir dosyalarının TCP 80 ve 443 trafiği yerel işleme gider. Diğer bağlantılar doğrudan yönlendirilir.
- Ayar değişiklikleri sonraki sistem bağlantısına uygulanır. Yalnızca seçili uygulamalar modunda liste boşsa yerel motor açılmaz. Şifreli DNS ayarı ayrı uygulanır.
- Trafik sayacı Windows sanal bağdaştırıcısını ölçer. Bu inceleme sağlayıcılar arası hız sıralaması veya Discord ses erişiminin doğrulaması içermez.

[Opera ve diğer ücretsiz planlar](ucretsiz-vpn-incelemesi.md) · [RUsolv ve önceki Windows karşılaştırması](vpn-platform-incelemesi.md)
