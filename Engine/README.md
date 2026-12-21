# Yerel ağ motoru

Bu dizindeki shroudly-core.exe, [Shroudly 2.7.8](https://github.com/umutxyp/Shroudly/tree/569748eb6e9c0b5212f00d3da425af6f1f22d60c) kaynak ağacından üretildi. Kaynak depoda Node.js ve Zig 0.15.2 ile aşağıdaki komut kullanıldı.

    node scripts/build-core.js --target win32-x64

Motorun kaynak lisansı SHROUDLY-LICENSE.txt dosyasındadır. Derleme yerel kullanıcı alanı motorunu içerir. SHA-256 7583ad997171f9d6f803ab24fb2b7c703039f2fd2960da5b2daeb00437377714.

## Windows sanal ağ bağdaştırıcısı

CODEGA VPN, sistem genelindeki mod için sing-box 1.14.8 Windows amd64 yürütülebilir dosyasını bağımsız bir işlem olarak başlatır. Standart tarayıcı modu bu bileşeni çalıştırmaz.

- [Tam sing-box kaynak ağacı, v1.14.8](https://github.com/SagerNet/sing-box/tree/v1.14.8)
- [Derleme ve kaynak bağımlılıkları](https://github.com/SagerNet/sing-box/blob/v1.14.8/docs/installation/build-from-source.md)
- [Sabit Windows dağıtımı](https://github.com/SagerNet/sing-box/releases/tag/v1.14.8)
- [Wintun kaynakları](https://git.zx2c4.com/wintun/)

Get-NetworkEngine.ps1, değiştirilmemiş bileşeni resmi dağıtımdan indirip arşiv ve EXE SHA-256 özetlerini doğrular. SING-BOX-NOTICE.txt ve SING-BOX-GPL-3.0.txt dosyaları sing-box telif bildirimi ve GPL lisansını içerir. windows-tun.json yapılandırması uygulamaya aittir.
