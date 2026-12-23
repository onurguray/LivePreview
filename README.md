# LivePreview

Windows 11'de fareyi bir video dosyasının üstünde beklet, imlecin hemen üstünde sessiz bir önizlemesi oynasın. Masaüstünde ve Dosya Gezgini'nde çalışır.

*[English below](#english)*

## Özellikler

- mp4, mkv, mov, avi, webm, wmv, m4v ve ts dosyaları
- Gezgin sekmeleri, arama sonuçları ve gizli dosya uzantılarıyla uyumlu
- Önizleme imleci takip eder, odağı çalmaz; tıklayınca veya tuşa basınca kapanır
- Yalnızca bulutta duran OneDrive dosyalarını atlar, yani onları indirmez
- Boştayken yaklaşık 48 MB RAM. Oynatıcı ayrı bir süreçte çalışır (oynarken yaklaşık 250 MB) ve 30 saniye kullanılmayınca kapanır

## Kurulum

Hazır paket henüz yok, kaynaktan derlenir. Windows 11 (x64) ve [.NET SDK 10](https://dotnet.microsoft.com/download) veya üstü gerekir.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Betik, videoları oynatan libmpv'yi (yaklaşık 30 MB) indirir, SHA-256 özetini doğrular ve uygulamayı `dist\LivePreview` klasörüne derler. Klasörü kalıcı bir yere taşıyıp `LivePreview.exe` dosyasını çalıştır.

Uygulama pencere açmaz, saatin yanındaki tepside durur. Önizlemeyi kapatmak, Windows ile başlatmak ve çıkmak için simgeye sağ tıkla.

## Ayarlar

`%APPDATA%\LivePreview\settings.json` dosyası, tepsi menüsünden önizlemeyi ilk kez açıp kapattığında oluşur. Değişiklikler uygulama yeniden başlayınca geçerli olur.

| Ayar | Varsayılan | Anlamı |
|---|---|---|
| `OpenDelayMs` | 300 | Önizleme açılmadan önceki bekleme (ms) |
| `SwitchDelayMs` | 100 | Başka videoya geçerken bekleme (ms) |
| `MaxSize` | 400 | Önizlemenin uzun kenarı (px) |
| `StartPercent` | 10 | Videonun yüzde kaçından başlayacağı |
| `UnloadAfterSeconds` | 30 | Boştaki oynatıcının kapanma süresi (sn) |
| `Extensions` | yukarıdakiler | Önizlenecek dosya uzantıları |

## Bilinen sınırlar

- Yalnızca masaüstü ve Dosya Gezgini desteklenir; web sayfaları ve "Dosya Aç" pencereleri desteklenmez.
- Çoklu monitör ve %100 dışındaki ekran ölçekleri henüz denenmedi.

## Geliştirme

```powershell
dotnet test LivePreview.slnx
```

Tasarım kararları ve ölçümler [PLAN.md](PLAN.md) dosyasında. Oynatma sorunlarında `LIVEPREVIEW_MPV_LOG` ortam değişkenine bir dosya yolu verirsen mpv günlüğü oraya yazılır.

## Lisans

Kod [MIT](LICENSE) lisanslıdır. libmpv bu depoda yer almaz; betik onu [zhongfly/mpv-winbuild](https://github.com/zhongfly/mpv-winbuild) adresinden LGPL derlemesi olarak indirir. mpv'nin lisansı için: [mpv-player/mpv](https://github.com/mpv-player/mpv).

---

## English

Hover over a video file on the Windows 11 desktop or in File Explorer and a muted preview plays right above the cursor.

- Works with Explorer tabs, search results and hidden file extensions
- Follows the cursor and never takes focus; closes on click or key press
- Skips cloud-only OneDrive files, so hovering never downloads them
- About 48 MB of RAM when idle. The player runs in a separate process (about 250 MB while playing) that exits after 30 seconds without use

**Build:** there is no prebuilt package yet. You need Windows 11 (x64) and the [.NET SDK 10](https://dotnet.microsoft.com/download) or later. Run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

The script downloads libmpv (about 30 MB), verifies its SHA-256 hash and builds the app into `dist\LivePreview`. Run `LivePreview.exe` from there and right-click the tray icon for options. The interface and code comments are in Turkish. Multiple monitors and display scaling other than 100% are untested.

The code is [MIT](LICENSE) licensed. libmpv is not included in this repository; it is downloaded as an LGPL build from [zhongfly/mpv-winbuild](https://github.com/zhongfly/mpv-winbuild).
