# Yerel ağ motoru

Bu dizindeki shroudly-core.exe, Shroudly 2.6.98 kaynak ağacının 8f3a56ee8da411e390b7b6b0d302e4ea8be25e91 revizyonundan üretildi. Kaynak depoda Node.js ve Zig 0.15.2 ile aşağıdaki komut kullanıldı.

    node scripts/build-core.js --target win32-x64

Motorun kaynak lisansı SHROUDLY-LICENSE.txt dosyasındadır. Derleme, çekirdek sürücüsü gerektiren gelişmiş motorun yerine yerel kullanıcı alanı motorunu içerir. SHA-256 d04a63b9bb39db7609ea9ce501bbbd3e68244973ced77e8ca571b0c6f5d4c5e5.

## Windows sanal ağ bağdaştırıcısı

CODEGA VPN, sistem genelindeki mod için sing-box 1.14.8 Windows amd64 yürütülebilir dosyasını bağımsız bir işlem olarak başlatır. Standart tarayıcı modu bu bileşeni çalıştırmaz.

- [Tam sing-box kaynak ağacı, v1.14.8](https://github.com/SagerNet/sing-box/tree/v1.14.8)
- [Derleme ve kaynak bağımlılıkları](https://github.com/SagerNet/sing-box/blob/v1.14.8/docs/installation/build-from-source.md)
- [Sabit Windows dağıtımı](https://github.com/SagerNet/sing-box/releases/tag/v1.14.8)
- [Wintun kaynakları](https://git.zx2c4.com/wintun/)

Get-NetworkEngine.ps1, değiştirilmemiş bileşeni resmi dağıtımdan indirip arşiv ve EXE SHA-256 özetlerini doğrular. SING-BOX-NOTICE.txt ve SING-BOX-GPL-3.0.txt dosyaları sing-box telif bildirimi ve GPL lisansını içerir. windows-tun.json yapılandırması uygulamaya aittir.
