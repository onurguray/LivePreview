# LivePreview: Uygulama Planı

Masaüstünde veya Dosya Gezgini'nde imleç bilgisayardaki bir video dosyasının üstünde durunca, imlecin hemen üstünde videonun sessiz bir önizlemesi oynar. İmleç ayrılınca kapanır.

Durum (24 Aralık 2026): 1.0.0 tamamlandı. **[doğrula]** işaretli noktalar henüz denenmedi.

## 1. Kapsam

**İlk sürümde var**
- Masaüstü ve Windows 11 Dosya Gezgini (sekmeler dahil)
- Tüm görünümler: simgeler, liste, ayrıntılar
- mp4, mkv, mov, avi, webm, wmv, m4v, ts
- Tepsi simgesi: aç/kapat, Windows ile başlat, çıkış

**İlk sürümde yok**
- Web sayfalarındaki videolar (kapsam dışı)
- "Dosya Aç" pencereleri ve üçüncü taraf dosya yöneticileri
- Önizlemede ses ve oynatma kontrolleri

## 2. Davranış

| Durum | Davranış |
|---|---|
| İmleç videonun üstünde 300 ms durur | Önizleme açılır |
| Oynatma | Sessiz, videonun %10'undan başlar, döngüde |
| Boyut | En fazla 400×400 px, videonun en-boy oranı korunur |
| Konum | İmlecin 16 px üstünde, yatayda ortalı. Üstte yer yoksa altında. Ekran dışına taşmaz |
| İmleç aynı dosyada hareket eder | Pencere imleci takip eder, video baştan başlamaz |
| Başka videoya geçilir | Pencere açık kalır, 100 ms sonra yeni video yüklenir |
| Dosyadan ayrılma, tıklama, sürükleme, tuşa basma | Hemen kapanır |
| Tam ekran uygulama veya oyun açık | İmlecin altındaki pencere Gezgin olmadığı için algılama kendiliğinden durur |

## 3. Teknoloji

| Parça | Seçim | Neden |
|---|---|---|
| Dil | C#, .NET 10 | Geliştirmesi basit, Win32 ve COM erişimi kolay |
| Pencere ve tepsi | WinForms | Kenarlıksız pencere ve tepsi simgesi hazır; oynatıcıya doğrudan HWND verilebilir |
| Win32, COM, UI Automation | CsWin32 | İmzaları elle yazmayı önler |
| Oynatıcı | libmpv | mkv dahil geniş format desteği, donanım hızlandırma, hızlı atlama |
| libmpv yükleme | `DllImport` | DLL ilk çağrıda, yani ilk önizlemede yüklenir |
| Ayarlar | `System.Text.Json` | Ek paket gerekmez |

**Elenen yollar**
- **Rust:** Boşta daha az RAM kullanır, ama geliştirmesi daha zahmetli. Oynatma hızı aynı olurdu, çünkü videoyu iki durumda da libmpv açar.
- **Gezgin'e shell eklentisi:** Bilgi balonu eklentileri yalnızca metin gösterir. Eklentideki bir hata Gezgin'i de çökertebilir.
- **Media Foundation (Windows'un kendi oynatıcısı):** Format desteği sistemdeki codec'lere bağlı.
- **ffmpeg ile önceden GIF/klip üretmek:** İlk gösterimde bekletir ve diskte önbellek yönetimi ister.

## 4. Mimari

```
İmleç takibi ──> Dosya bulucu ──> Durum yöneticisi ──> Önizleme penceresi
(50 ms timer)    (UIA + Shell)    (gecikme, iptal)     (WinForms + libmpv)
```

### 4.1 İmleç takibi
- 50 ms'de bir `GetCursorPos`. Global fare kancası kullanılmaz; yavaşlarsa tüm sistemin faresini etkiler.
- İmlecin altındaki pencere `WindowFromPoint` + `GetAncestor(GA_ROOT)` ile bulunur. Sınıfı `CabinetWClass` (Gezgin), `Progman` veya `WorkerW` (masaüstü) değilse başka iş yapılmaz.
- Önizleme açıkken dosya 200 ms'de bir yeniden sorgulanır; böylece imleç sabitken yapılan kaydırma da yakalanır.

### 4.2 Dosya bulucu (en riskli parça)
Ayrı bir arka plan iş parçacığında çalışır, çünkü Gezgin meşgulken çağrılar bloklanabilir.

1. UI Automation `ElementFromPoint` ile imlecin altındaki öğe alınır, üst öğelere çıkılarak `ListItem` bulunur.
2. `IShellWindows` ile o pencereye ait Gezgin görünümleri listelenir. Masaüstü için `FindWindowSW` + `SWC_DESKTOP` kullanılır.
3. **Sekmeler:** Aynı pencerenin her sekmesi ayrı kayıttır. Etkin sekme, `IShellBrowser::GetWindow` penceresi imlecin altındaki pencereyi içeren sekmedir. Bu çağrı STA iş parçacığı ister, MTA'da `8001010D` verir. Tek ve çok sekmeyle denendi.
4. `IFolderView2` üzerinden öğe bulunur ve `SIGDN_FILESYSPATH` ile tam yolu alınır.
   - Eşleme: Gezgin'de UIA `AutomationId` öğenin sırasıdır. Masaüstünde boştur, orada kardeş öğeler sayılır. İkisi de denendi; ad da ayrıca karşılaştırılır.
   - Yedek: görünen ada göre eşleme. Uzantılar gizliyse `a.mp4` ile `a.mkv` ayırt edilemeyebilir; birden çok eşleşmede önizleme açılmaz.
5. Uzantı video listesinde değilse sonuç boştur.

Klasör yolu ile görünen adı birleştirmek yeterli değildir: gizli uzantılarda, arama sonuçlarında ve kitaplıklarda yanlış yol verir.

**OneDrive:** `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` taşıyan dosyalar atlanır. Aksi halde imleci gezdirmek dosyaları indirir.

### 4.3 Durum yöneticisi
`Boşta → Bekliyor → Açık → Boşta`

Her istek bir sıra numarası taşır. Geç gelen eski sonuçlar atılır; yoksa hızlı gezinmede yanlış video açılır.

### 4.4 Önizleme penceresi
- Stiller: `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`. Odak çalmaz, görev çubuğunda görünmez.
- `SW_SHOWNOACTIVATE` ile gösterilir, köşeler `DwmSetWindowAttribute` ile yuvarlatılır.
- Pencere imlecin altına girmemelidir. Girerse dosya algılaması kesilir ve pencere yanıp söner. 16 px boşluk bunu önler.
- İlk kare hazır olmadan gösterilmez; siyah kutu görünmez.
- Per-Monitor V2 DPI kullanılır.

### 4.5 Oynatıcı
Önizleme penceresi ve libmpv ayrı bir yardımcı süreçte (`LivePreview.exe --player`) çalışır. Aynı süreçte denendiğinde libmpv kapatıldıktan sonra bile yaklaşık 150 MB geri gelmedi; süreç kapanınca tamamı geri geliyor.

1. Uygulama açılırken başlatılmaz.
2. İmleç bir videonun üstüne gelince, 300 ms'lik bekleme sırasında başlatılır ve ekran kartını hazırlar.
3. Açıkken videolar aynı süreçte `loadfile` ile değiştirilir. Pencere imleci kendisi takip eder.
4. Son önizlemeden 30 saniye sonra süreç kapatılır (`settings.json`: `UnloadAfterSeconds`).
5. Oynatıcı çökerse ana uygulama çalışmaya devam eder ve o dosyayı atlar.

```
wid=<pencere HWND>   hwdec=auto-safe   aid=no         sid=no
start=10%            loop-file=inf     hr-seek=no     osc=no
idle=yes             profile=fast      input-default-bindings=no
```

Önizleme her kapandığında `stop` gönderilir. Oynarken yeniden adlandırma denendi, çalışıyor. Silme **[doğrula]**.

## 5. Proje yapısı

```
LivePreview/
├─ PLAN.md
├─ LivePreview.slnx
├─ src/LivePreview/
│  ├─ Program.cs             başlatma, tek örnek kontrolü
│  ├─ TrayIcon.cs            tepsi simgesi ve menüsü
│  ├─ Settings.cs            %APPDATA%\LivePreview\settings.json
│  ├─ HoverController.cs     timer, sorgular, açma/kapatma
│  ├─ PlayerClient.cs        yardımcı süreci başlatır ve yönetir
│  ├─ PlayerHost.cs          yardımcı sürecin kendisi
│  ├─ HoverState.cs          durum yöneticisi
│  ├─ ExplorerItemResolver.cs  imlecin altındaki dosyanın yolu
│  ├─ PreviewForm.cs         önizleme penceresi
│  ├─ PreviewPlacer.cs       konum hesabı
│  └─ MpvPlayer.cs           libmpv yükleme ve oynatma
├─ scripts/                 libmpv indirme, paketleme, simge
└─ tests/LivePreview.Tests/  konum hesabı ve durum geçişleri
```

Faz 0 denemesi ayrı proje değildir; uygulama `--probe` ile açılınca bulduğu yolları konsola yazar.

## 6. Fazlar

**Faz 0: Risk denemesi.** İmlecin altındaki dosyanın tam yolunu yazan bir konsol uygulaması.
*Bitti:* İki sekmeli pencerede, masaüstünde, arama sonuçlarında ve uzantılar gizliyken doğru yolu veriyor. Sonuç kötüyse 4.2 değişir, diğer parçalar etkilenmez.

**Faz 1: Oynatıcı.** Verilen dosyayı imlecin üstünde oynatan pencere.
*Bitti:* Odak çalmıyor, mp4 ve mkv oynuyor, ekran kenarlarında taşmıyor. libmpv kapatılıp yeniden açılabiliyor ve bellek ölçümü yapılmış.

**Faz 2: Birleştirme.** Durum yöneticisi, gecikmeler, iptal.
*Bitti:* Bölüm 2'deki tablonun tamamı çalışıyor; 50 video üzerinde hızlı gezinmede yanlış video veya takılma yok.

**Faz 3: Günlük kullanım.** Tepsi simgesi, ayarlar, Windows ile başlatma, OneDrive kontrolü.
*Bitti:* Bir gün açık kaldığında sorun çıkarmıyor ve bellek sürekli artmıyor.

**Faz 4: Paketleme.** `scripts/publish.ps1`: exe ve `libmpv-2.dll`; .NET 10 Desktop Runtime ayrıca gerekir. libmpv depoya konmaz, betikle indirilir (LGPL).

## 7. Hedefler

| Ölçüt | Hedef | Ölçülen |
|---|---|---|
| Bekleme sonrası ilk kare, oynatıcı açıkken | < 200 ms | 63-114 ms |
| Bekleme sonrası ilk kare, oynatıcı kapalıyken | < 400 ms | 141-396 ms |
| Boşta CPU | < %0,5 | %0,00 |
| Boşta bellek (oynatıcı kapalı) | < 60 MB | 48 MB (11 MB özel) |
| Oynatırken eklenen bellek (1080p) | < 250 MB | 251-257 MB, sınırda |

Ölçümler 24 Aralık 2026'da üretilmiş test videolarıyla yapıldı (H.264 1080p, HEVC 4K, dikey H.264, MPEG-4 AVI).

## 8. Riskler

| Risk | Önlem |
|---|---|
| Windows güncellemesi Gezgin'in iç yapısını değiştirir | Algılama tek sınıfta toplanır; yol bulunamazsa sessizce önizleme açılmaz |
| Gezgin'in kendi bilgi balonu çakışır | Balon genelde imlecin altında çıkar, önizleme üstte |
| Ağ sürücüsü yavaş | Yükleme 2 saniyeyi geçerse iptal |
| libmpv kapatılınca bellek geri gelmez (yaşandı) | Oynatıcı ayrı süreçte çalışıyor, süreç kapanınca bellek geri geliyor |
| Bozuk video | mpv hata olayı dinlenir, dosya oturum boyunca atlanır |

## 9. Gerekenler

- **.NET SDK:** 10 veya üstü
- **libmpv:** `src/LivePreview/lib/libmpv-2.dll`. Kaynak: zhongfly/mpv-winbuild, `mpv-dev-lgpl-x86_64-20261223-git-af4a2cd749.7z`
- **Denenmeyenler:** %100 dışındaki ölçekler ve çoklu monitör **[doğrula]**
