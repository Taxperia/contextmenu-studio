# ContextMenu Studio

<div align="center">

**Windows 10 ve Windows 11 için modern, profesyonel sağ tıklama menüsü yöneticisi**

Yönet · Temizle · Kişiselleştir — registry'yi elle kurcalamadan

[![.NET](https://img.shields.io/badge/.NET-10-LTS-blue)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey)](#gereksinimler)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

</div>

---

ContextMenu Studio, Windows'ta sağ tıkladığınızda görünen her şeyi görmenizi, anlamanızı ve
yönetmenizi sağlayan açık kaynaklı bir masaüstü uygulamasıdır: klasik menü girdileri, shell
uzantı işleyicileri, Gönder menüsü ve Yeni oluştur menüsü — masaüstü, dosyalar, klasörler,
disk sürücüleri, Bu Bilgisayar ve Geri Dönüşüm Kutusu için.

Uygulamanın yaptığı her değişiklik önce yedeklenir, geri alınabilir bir işlem geçmişine
kaydedilir ve gereken en düşük ayrıcalıkla uygulanır (uygulama hiçbir zaman sürekli
yönetici olarak çalışmaz).

> 🌍 Diğer dillerde README: [English](README.md)

## Özellikler

- **Menü Yöneticisi** — tüm sağ tıklama menüsü konumları tek ekranda: dosyalar, klasörler,
  klasör arka planı/masaüstü, disk sürücüleri, Bu Bilgisayar, Geri Dönüşüm Kutusu, Gönder
  menüsü, Yeni oluştur menüsü ve uzantıya özel girdiler. Etkinleştirme/devre dışı bırakma,
  yeniden adlandırma, ikon değiştirme, "yalnızca Shift", üst/alt konumlandırma, güvenli silme,
  favoriler, toplu filtreler.
- **Menü Oluşturucu** — kod yazmadan kendi girdilerinizi oluşturun: uygulama çalıştırma,
  dosya/klasör/URL açma, CMD/PowerShell/Python/Node komutları, BAT/betik dosyaları,
  yönetici olarak çalıştırma, parametreler ve çalışma dizini, seçilen yolu aktarma, alt menüler,
  ikonlar, çoklu seçim davranışı, uzantıya özel hedefleme. Her şey uygulama öncesinde doğrulanır.
- **Görsel Editör** — uygulamanın yönettiği öğeler için sürükle-bırak sıralama; Windows 10/11
  açık/koyu önizleme. Önizleme, klasik menülerin gerçekte gösterebileceğini birebir yansıtır —
  Windows'un desteklemediği hiçbir şey taklit edilmez.
- **Şablonlar** — otomatik bağımlılık tespiti ile 40'tan fazla tek tıkla menü öğesi
  (geliştirici araçları, dosya yönetimi, sistem araçları, medya araçları).
- **Temizleme ve Analiz** — kaldırılan programlardan kalan girdiler, kayıp komut hedefleri,
  yetim CLSID'ler, eksik işleyici DLL'leri, bozuk ikonlar, yinelenenler ve boş fiiller.
  Onayınız olmadan hiçbir şey silinmez.
- **Profiller** — tüm menü düzeninizi yakalayın ve senaryolar arasında geçiş yapın
  (yazılımcı, oyuncu, tasarımcı, sistem yöneticisi, minimalist veya kendi profiliniz).
  Geçiş yalnızca profilin açıkça yakaladığı öğelere dokunur.
- **Yedekleme ve Geri Yükleme** — değişiklik öncesi otomatik yedekler, manuel yedekler,
  bütünlük doğrulaması (SHA-256), JSON ve .reg dışa aktarma, saklama süresi temizliği.
  Yedekler yalnızca işlemle ilgili anahtarları içerir — ilgisiz sistem kayıtlarını asla.
- **Registry Editörü** — menüyle ilgili anahtarlar için, varsayılan olarak salt okunur olan,
  HKCU/HKLM ayrımı, 32/64 bit görünümleri, arama, Regedit'te açma ve anahtar başına değişiklik
  geçmişi sunan kapsamlı bir editör.
- **Windows 11 entegrasyonu** — otomatik sürüm algılama, belgelenmiş klasik menü anahtarı ve
  paketlenmiş (IExplorerCommand) modern menü sağlayıcılarının tespiti. Modern girdiler yalnızca
  bilgi amaçlı algılanır; uygulamanın registry ile yapılabilecekler konusunda dürüst olması
  sağlanır.
- **7 dil** — Türkçe, English, Deutsch, Français, Español, Русский, 简体中文.
  Dil paketleri düz JSON dosyalarıdır — yeni dil için yeniden derleme gerekmez.
- **Güncelleme sistemi** — SHA-256 ile doğrulanan indirmelerle GitHub Releases tabanlı
  güncelleme kontrolü (kararlı/beta kanalları).

## Gereksinimler

| | |
|---|---|
| İşletim sistemi | Windows 10 (1809+) veya Windows 11 |
| Mimari | x64 (kullanılabilir olduğu yerde ARM64 derlemeleri) |
| Çalışma zamanı | Bağımsız derlemeler .NET gerektirmez; framework bağımlı derlemeler [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) ister |
| Ayrıcalıklar | Standart kullanıcı. Yalnızca makine düzeyi anahtarlar yazılması gerektiğinde işlem başına yönetici onayı istenir |

## Kurulum

[Sürümler](https://github.com/Taxperia/contextmenu-studio/releases) sayfasından indirin:

- **Kurulum dosyası (`.exe`, x64)** — Başlat menüsü kısayolu, isteğe bağlı masaüstü kısayolu ve
  temiz kaldırma (özel menü öğelerinizi koruma seçeneğiyle) sunan kullanıcı başına kurulum.
- **MSI (x64)** — kurumsal dağıtım için.
- **Portable ZIP (x64 ve ARM64)** — ZIP'i açıp `ContextMenuStudio.exe` dosyasını çalıştırın.

## Kaynaktan derleme

```bash
git clone https://github.com/Taxperia/contextmenu-studio.git
cd contextmenu-studio
dotnet build ContextMenuStudio.slnx -c Release
dotnet test tests/ContextMenuStudio.Tests
dotnet run --project src/ContextMenuStudio.App
```

### Sürüm paketleme

```bash
# x64 portable
dotnet publish src/ContextMenuStudio.App -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=false -o publish/x64
```

GitHub Actions iş akışı (`.github/workflows/build.yml`) x64 ve ARM64 derlemelerini yapıp
testleri çalıştırır. `v*` etiketlerinde portable ZIP, MSI ve EXE dosyalarını paketler.

## Proje yapısı

```
ContextMenuStudio.slnx
├── src/
│   ├── ContextMenuStudio.Core/           # Etki alanı modelleri, soyutlamalar (UI/shell bağımsız)
│   ├── ContextMenuStudio.Infrastructure/ # Registry, SQLite, yedekleme, shell API'leri, güncelleme
│   └── ContextMenuStudio.App/            # WPF arayüzü (MVVM, Fluent esinli tasarım sistemi, i18n)
├── tests/ContextMenuStudio.Tests/        # Birim ve entegrasyon testleri (sahte registry, izole DB)
├── installer/                            # Inno Setup betiği + WiX tanımları
├── scripts/                              # İkon üretici, paketleme yardımcıları
└── .github/                              # İş akışları, issue/PR şablonları
```

**Önemli tasarım kararları**

- Tüm registry erişimi `IRegistryStore` arayüzünden geçer — testler bellek içi uygulamayla
  çalışır, gerçek registry'ye asla dokunmaz.
- Uygulama `asInvoker` olarak çalışır; HKLM yazmaları tek seferlik yükseltilmiş yardımcı
  süreçle (`--apply-registry-ops`) yapılır, UAC yalnızca gerçekten gerektiğinde görünür.
- Etkinleştirme/devre dışı bırakma belgelenmiş shell mekanizmalarını kullanır: `LegacyDisable`
  fiil değeri, kullanıcı başına `Shell Extensions\Blocked` listesi ve SendTo kısayollarında
  gizli özniteliği.
- Özel öğeler `HKCU\Software\Classes` altına kaydedilir (geçerli kullanıcı için HKCR'ye
  birleşir), bu yüzden hiçbir zaman yönetici hakkı gerektirmez.
- Her değişiklik: doğrula → yedekle → uygula → geri alma durumunu kaydet → shell'e bildir.

## Güvenlik ve gizlilik

- Telemetri yok, reklam yok, tamamen çevrimdışı çalışır.
- İçe aktarılan profillerdeki çalıştırılabilir komutlar gösterilmeden önce doğrulanır.
- Kritik Windows girdileri silinmeye karşı korunur.
- Güvenlik açıklarını bildirmek için [SECURITY.md](SECURITY.md) dosyasına bakın.

## Katkıda bulunma

Katkılar memnuniyetle karşılanır! [CONTRIBUTING.md](CONTRIBUTING.md) ve
[yol haritasına](ROADMAP.md) göz atın. Başlangıç için uygun işler `good first issue`
etiketiyle işaretlenir.

## Lisans

[MIT](LICENSE) © ContextMenu Studio Contributors
