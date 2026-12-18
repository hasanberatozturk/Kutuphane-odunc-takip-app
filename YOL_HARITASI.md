# Yol Haritası: Kütüphane Kitap Ödünç Alma ve Takip Uygulaması

Kaynak: Final projesi dokümanı (1-2 kişilik grup, 100 puan). **Bu dosya ile proje dokümanı çelişirse proje dokümanı geçerlidir.**

## 1. Amaç ve roller

Blazor ile üyelerin kitap arayıp ödünç aldığı, süre uzattığı ve kayıtlarını izlediği; görevlinin kataloğu yönettiği, iadeleri işlediği ve gecikenleri izlediği bir uygulama.

| Rol | Yetkiler |
|---|---|
| Üye (`Uye`) | Katalog arama, ödünç alma, kendi kayıtlarını görme, uygun süreyi uzatma |
| Görevli (`Gorevli`) | Katalog ve kopya sayısı yönetimi, iade işleme, gecikenleri listeleme |

## 2. Teknolojiler

"Zorunlu" sütunu dokümanda istenenleri, diğerleri bizim tercihimizi gösterir.

| Konu | Seçim | Dayanak |
|---|---|---|
| Framework | .NET 10 SDK (LTS), C# | Tercih (dersin sürüm şartı varsa ona uyulur) |
| Arayüz | Blazor Web App, Interactive Server | Blazor Web App zorunlu, render modu tercih |
| Veri erişimi | EF Core, Code First + migration | EF Core zorunlu |
| Veritabanı | SQLite | İlişkisel zorunlu, SQLite tercih (kurulum gerektirmez) |
| Oturum ve rol | ASP.NET Core Identity | Oturum ve rol zorunlu, Identity tercih |
| Formlar | `EditForm`, `DataAnnotationsValidator`, `ValidationMessage` | Zorunlu |
| Stil | Özel CSS (CSS isolation) + şablondaki Bootstrap | Tercih |
| Test | xUnit | Ek (istenmiyor, son kopya kuralını kanıtlamak için) |

Başlangıç komutu:

```bash
dotnet new blazor -n KutuphaneTakip -au Individual -int Server
```

## 3. Klasör yapısı

```
KutuphaneTakip/
  Components/
    Account/          (Identity sayfaları, şablondan)
    Layout/
    Pages/            Books, BookDetail, MyLoans, MyLoanDetail
    Pages/Staff/      StaffLoans, StaffBooks
    Shared/           BookList, BookDetails, BorrowForm, LoanStatus, BookEditForm
  Data/               ApplicationDbContext, ApplicationUser, Migrations, SeedData, books.json
  Models/             Book, Category, Loan, LoanDates
  Services/           CatalogService, LoanService
  wwwroot/
KutuphaneTakip.Tests/
README.md
```

## 4. Veri modeli

| Varlık | Alanlar | İlişki |
|---|---|---|
| `ApplicationUser` | Identity alanları, `FullName`, e-posta | 1 üye → N ödünç |
| `Category` | `Id`, `Name` (benzersiz) | 1 kategori → N kitap |
| `Book` | `Id`, `Title`, `Author`, `CategoryId`, `Publisher`, `PublishYear`, `CoverImageUrl`, `TotalCopies` | 1 kitap → N ödünç |
| `Loan` | `Id`, `Code` (benzersiz), `BookId`, `MemberId`, `BorrowedAt`, `DueAt`, `IsExtended`, `ExtendedAt`, `ReturnedAt` | Üye ve kitaba bağlı |

- **Kullanılabilir kopya** ayrı bir sayaç olarak saklanmaz: `TotalCopies - (ReturnedAt == null olan kayıt sayısı)`. Böylece sayaç kayıtlarla tutarsız hale gelemez.
- `Loan` üzerinde filtreli benzersiz indeks: `(BookId, MemberId) WHERE ReturnedAt IS NULL`.
- Dokümandaki `LoanDates` record'u durum hesabında kullanılır.
- Tarihler `DateTime` UTC saklanır, ekranda Türkiye saatiyle gösterilir.

## 5. İş kuralları (hepsi sunucuda, servis katmanında)

**Durum hesabı**
- `ReturnedAt` dolu → İade edildi
- Boş ve `şimdi > DueAt` → Gecikmiş
- Diğer → Aktif

**Ödünç alma**
1. Kullanıcı oturum açmış ve `Uye` rolünde olmalı.
2. Aynı kitaba ait iade edilmemiş kaydı olmamalı.
3. Kullanılabilir kopya > 0 olmalı.
4. Benzersiz kod üretilir, `DueAt = BorrowedAt + 14 gün`.

**Uzatma**
- Yalnızca kendi kaydı, iade edilmemiş, süresi geçmemiş ve daha önce uzatılmamış.
- `DueAt = DueAt + 7 gün`, `IsExtended = true`.
- İkinci uzatma, gecikmiş kayıt ve iade edilmiş kayıt anlaşılır bir mesajla reddedilir.

**İade**
- Yalnızca görevli. `ReturnedAt` boşsa doldurulur.
- Aynı kayıt için tekrar iade hiçbir şeyi değiştirmez.

**Katalog**
- `TotalCopies`, iade edilmemiş ödünç sayısının altına düşürülemez.
- Ödünç geçmişi olan kitap silinmez.

**Eşzamanlılık**
- Ödünç alma ve kopya sayısı güncelleme, kontrol + kayıt tek bir transaction içinde yapılır. `Microsoft.Data.Sqlite` transaction'ı varsayılan olarak yazma kilidini baştan alır, ikinci istek birincinin bitmesini bekler ve güncel sayıyı okur. `deferred: true` kullanılmaz.
- Uzatma ve iade koşullu güncelleme ile yapılır (`ExecuteUpdateAsync`, koşullar `Where` içinde).
- Benzersiz indeks ihlali yakalanır ve kullanıcıya mesaj olarak gösterilir.
- Servisler `IDbContextFactory` ile her işlemde yeni `DbContext` açar.

**Erişim**
- Üye kimliği formdan veya URL'den alınmaz, oturumdan okunur.
- Başkasının kaydını açma veya değiştirme isteği sunucuda reddedilir.

## 6. Sayfalar ve bileşenler

| Rota | İşlev | Erişim |
|---|---|---|
| `/books` | Liste, ad/yazar araması, kategori filtresi | Herkes (tercih) |
| `/books/{id}` | Bilgiler, kullanılabilir kopya, ödünç alma | Görüntüleme herkes, ödünç alma üye |
| `/my-loans` | Aktif, gecikmiş, iade edilmiş kayıtlar, kalan gün, uzatma | Üye |
| `/my-loans/{code}` | Kayıt ayrıntısı ("Kayıt erişimi" senaryosu için) | Yalnızca kaydın sahibi |
| `/staff/loans` | İade onayı, gecikme listesi | Görevli |
| `/staff/books` | Katalog ve kopya yönetimi | Görevli |

Bileşenler: `BookList`, `BookDetails`, `BorrowForm`, `LoanStatus`, `BookEditForm`. Veri `[Parameter]` ile aşağı, olaylar `EventCallback` ile yukarı taşınır. `BorrowForm` ad soyad ve e-postayı profilden doldurur ve doğrular.

## 7. Arayüz fikri (özgün kısım)

Tema: **kütüphane ödünç kartı**.
- Sıcak kağıt tonu zemin, koyu yeşil ana renk, damga kırmızısı yalnızca uyarılar için.
- Başlıklarda serif, metinde sans yazı tipi.
- Kitaplar kapak kartları olarak, kapak görseli yoksa başlıktan üretilen renkli kapak.
- Ödünç kayıtları "teslim tarihi damgalı kart" görünümünde, kalan gün büyük yazıyla.
- Durum yalnızca renkle değil yazıyla da belirtilir.
- Mobilde tek sütun, görevli tabloları kart görünümüne döner.

## 8. Örnek veri ve hesaplar

- En az 15 kitap, en az 4 kategori. Vizedeki `books.json` başlangıç verisi olarak kullanılabilir.
- Hesaplar (kurgusal): `uye1@ornek.local`, `uye2@ornek.local`, `gorevli@ornek.local`. Demo şifreleri README'de yazılır.
- En az 1 kitap `TotalCopies = 1` ve boşta (son kopya senaryosu).
- En az 1 gecikmiş kayıt (seed anına göre geçmiş tarihli), `uye1` adına.
- Seed tekrar çalışınca veri çoğaltmaz ve mevcut kayıtları sıfırlamaz.
- Veritabanını sıfırlama: `.db` dosyasını silip uygulamayı yeniden başlatmak.

## 9. Aşamalar

Her aşama sonunda: `dotnet build` hatasız, ilgili akış elle denenmiş, git commit atılmış ve kod birlikte gözden geçirilmiş olmalı.

### Aşama 0: Hazırlık
- [ ] .NET 10 SDK, Git, `dotnet-ef` aracı kurulu
- [ ] Proje dokümanı `docs/` klasöründe, vizedeki `books.json` varsa `Data/` altında
- **Bitti:** `dotnet --version` ve `dotnet ef --version` çalışıyor

### Aşama 1: İskelet
- [ ] Şablondan proje ve çözüm, `.gitignore`
- [ ] Şablon çalıştırılıp giriş sayfası denenir
- [ ] Ortak yerleşim ve menü (role göre)
- **Bitti:** Uygulama açılıyor

### Aşama 2: Veri modeli ve örnek veri
- [ ] Modeller, `ApplicationDbContext`, ilişkiler, indeksler
- [ ] Migration, seed (kitaplar, kategoriler, roller, hesaplar, gecikmiş kayıt)
- **Bitti:** Boş veritabanından tek komutla kurulum yapılıyor, yeniden başlatmada veri korunuyor

### Aşama 3: Oturum ve yetkilendirme
- [ ] Roller, `[Authorize]` kuralları, erişim reddedildi sayfası
- [ ] Kayıt ol bağlantısı ve sayfası kapatılır (dokümanda istenmiyor)
- **Bitti:** Üye `/staff/*` sayfalarına giremiyor

### Aşama 4: Katalog
- [ ] `/books`, `/books/{id}`, `BookList`, `BookDetails`, arama ve filtre
- **Bitti:** Ad, yazar ve kategori filtresi birlikte çalışıyor

### Aşama 5: İş kuralları
- [ ] `LoanService`: ödünç, uzatma, iade, erişim denetimi, transaction
- [ ] xUnit testleri: 14 gün, tek uzatma, gecikmiş red, son kopya (eşzamanlı), tekrar iade, başka üyenin kaydı
- **Bitti:** Tüm testler geçiyor

### Tema temeli
- [x] 7. bölümdeki tema: renk değişkenleri, açık renkli yan menü, başlıktan üretilen kapak
- [x] Açılış sayfası katalog (`/` adresi `/books`a yönlenir)
- [x] Giriş, erişim reddedildi ve bulunamadı sayfaları temada
- **Bitti:** Katalog, giriş ve hata sayfaları 375 px ve 1440 px genişlikte okunabilir
- Bundan sonra her aşamanın ekranları bu temayla yapılır.

### Aşama 6: Üye ekranları
- [ ] `BorrowForm`, `/my-loans`, `/my-loans/{code}`, `LoanStatus`
- **Bitti:** Her işlemde anlaşılır başarı veya hata mesajı görünüyor

### Aşama 7: Görevli ekranları
- [ ] `/staff/loans`, `/staff/books`, `BookEditForm`
- **Bitti:** Kopya sayısı alt sınırın altına düşürülemiyor

### Aşama 8: Arayüz son kontrolü
- [ ] Tüm ekranlarda 375 px ve 1440 px kontrolü, renk karşıtlığı, klavyeyle gezinme
- [ ] Görevli tablolarının mobilde kart görünümüne dönmesi
- **Bitti:** 375 px ve 1440 px genişlikte okunabilir

### Aşama 9: Kabul senaryoları ve teslim
- [ ] 10. bölümdeki senaryolar çalıştırılır, sonuçlar README'ye yazılır
- [ ] README, temiz klasörde kurulum denemesi
- [ ] Video (5-15 dakika)
- [ ] ZIP/RAR (`bin/`, `obj/` hariç, örnek veriler dahil)

## 10. Kabul senaryoları

Çakışma senaryolarında iki ayrı oturum kullanılır (ör. normal pencere + gizli pencere).

| Senaryo | Adımlar | Beklenen |
|---|---|---|
| Geçerli ödünç ve uzatma | `uye1` ödünç alır, uzatır, tekrar uzatmayı dener, uygulama yeniden başlatılır | 14 gün, +7 gün, ikinci uzatma reddedilir, kayıt ve tarih görünür |
| Son kopya | İki üye aynı son kopyayı ister | Tek kayıt oluşur, sayı 0'ın altına inmez |
| İade ve gecikme | Görevli gecikmiş kaydı bulur, iade alır, tekrar iade dener | Kopya bir kez artar, tekrar iade stoğu değiştirmez |
| Kayıt erişimi | `uye2`, `uye1`'in `/my-loans/{code}` adresini açar | Erişim reddedilir, kayıt değişmez |

Not: İkinci iade ve reddedilen uzatma, düğme gizlendiği için arayüzden denenemeyebilir. İki sekme açıp eski sekmedeki düğmeye basarak gösterilebilir.

## 11. Teslim ve puanlama

**README.md (veya proje.txt) içeriği:** öğrenci numaraları, ad soyad, grup içi görev paylaşımı, SDK ve veritabanı bilgisi, kurulum ve çalıştırma adımları, deneme hesapları, kabul senaryosu sonuçları (hesap, adımlar, gözlenen sonuç), eksik işlevler.

| Ölçüt | Puan | Aşama |
|---|---|---|
| Ana iş akışı ve iş kuralları | 25 | 4-7 |
| Veritabanı ve kalıcılık | 20 | 2 |
| Oturum ve yetkilendirme | 15 | 3, 5 |
| Blazor bileşenleri ve arayüz | 15 | 4, 6-8 |
| Video ve dokümantasyon | 25 | 9 |

**Video planı:** giriş ve hesaplar → 4 kabul senaryosu → ana iş akışının kodu (`LoanService`, yetkilendirme, bileşenler) → eksikler.

## 12. Claude Code ile çalışma

1. Boş bir klasör aç. `CLAUDE.md` ve `YOL_HARITASI.md` dosyalarını köküne, proje dokümanını `docs/` içine koy.
2. O klasörde `claude` çalıştır ve şunu yaz:

> CLAUDE.md, YOL_HARITASI.md ve docs/ içindeki proje dokümanını oku. Çelişki veya eksik görürsen söyle. Sonra yalnızca Aşama 0 ve Aşama 1'i yap, bitince ne yaptığını anlat ve onayımı bekle.

3. Sonraki aşamalar için: `Aşama 2'yi yap. Bitince kodu bana kısaca açıkla.`

Demoda kodu senin anlatman istendiği için anlamadığın yeri sormadan sonraki aşamaya geçme.
