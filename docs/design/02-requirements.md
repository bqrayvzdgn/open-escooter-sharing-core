# 02 — Paydaşlar ve gereksinimler

**Aşama:** 2/5 (Vizyon → **Gereksinimler** → Alan modelleme → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Taslak, proje sahibinin onayını bekliyor
**Tarih:** 2026-12-14
**Girdi:** [01-vision.md](01-vision.md)

Bu doküman *ne* gerektiğini yazar, *nasıl* yapılacağını yazmaz. Her gereksinimin bir kimliği var (`FR-…`, `NFR-…`). Sonraki aşamalardaki her modül, olay ve karar bu kimliklere bağlanır. Bağlanamayan bir şey core'a girmez.

Öncelik etiketleri:
- **Yasal:** Yönetmelik istiyor. Olmazsa Kıyı Mobilite faaliyet gösteremez.
- **Temel:** Yasal değil ama bu yetenek olmadan operatör ilk gün çalışamaz.
- **Sonra:** Core'a ait, fakat ilk sürüm onsuz da çalışır.

---

## 1. Mevzuat: doğrulanmış girdiler

01'deki "doğrulanacak" maddeler yönetmelik metninden kontrol edildi. Bu tablo 01 §4'ün yerini alır.

**Kaynak notu:** Resmî konsolide metin (mevzuat.gov.tr) açılamadı. Okunan metinler şunlar:
- 2 Aralık 2025 tarihli değişiklik (Resmî Gazete 33095), resmî metin.
- Lexpera konsolide metni ("Sürüm 3"), resmî değil. 1.–21. maddeler tam okundu, sonrası yalnızca özetten.

Madde numaraları kod yazılmadan önce resmî metinle bir kez daha karşılaştırılmalı. Sayısal eşiklerin hepsi ayardan gelir, koda gömülmez.

| Madde | Hüküm | Core'a etkisi |
|---|---|---|
| 4(1)(c) | Skuter en fazla 25 km/sa | Varsayılan azami hız ayarı |
| 16(9) | 15 yaşını bitirmemiş olana hizmet verilemez | FR-ID-03 |
| 15(1)–(3) | Kullanıcı sözleşmesi zorunlu, elektronik olabilir. Sözleşmede ad, soyad, cinsiyet ve T.C. kimlik no (yabancılar için uyruk ve pasaport no) bulunur | FR-ID-02, NFR-SEC-03 |
| 12(1), 12(3) | Yasak bölgeleri ve park/şarj alanlarını UKOME ya da il trafik komisyonu belirler. Bölge hız sınırları da onlardan gelir, en fazla 25 km/sa | FR-ZN-01 (bölge verisi dışarıdan gelir) |
| 16(10) | Yasak bölgeler ve hız sınırları için coğrafi çitleme uygulanır. Bölgeye yaklaşınca sesli uyarı verilir. Bölgeye girince hız kademeli olarak **6 km/sa**'e düşürülür. Devrilmede telefonla iletişim kurulur ve kaza verisi kaydedilir. Çitleme verisi U-Net üzerinden İdare ile paylaşılır | FR-ZN-03, FR-ZN-04, FR-DV-05, FR-RP-03 |
| 16(12)(g) | Uygulamada sürülemeyen ve park edilemeyen yerlerin haritası gösterilir | FR-ZN-02 |
| 16(13) | Yaya ve trafik akışını engelleyecek şekilde park edilmiş skuter **2 saat içinde** toplanır | FR-OP-04 |
| 16(1) | İzinli alan dışındaki skuter **48 saat içinde** geri getirilir | FR-OP-04 |
| 16(17) | Skuter en az **%20 şarjla** hizmete verilir | FR-FL-05 |
| 16(11) | İlçedeki filo, izin verilen sayının %70–%130'u arasında tutulur (Kasım–Şubat arası alt sınır %40) | FR-FL-06 |
| 16(2) | Seri no ya da plaka, konum ve sözleşme verisi U-Net'e gönderilir. Sıklık: yolculukta **3 dakikada bir**, yolculuk bitince **10 dakika içinde**, yolculuk dışında her konum değişiminde. Biçim, İdare'nin belirleyeceği bir web servisi | FR-RP-01, FR-RP-02 |
| 16(19) | Kaza ve şikâyetler aylık olarak U-Net'e raporlanır | FR-RP-03, FR-IN-01 |
| 16(12) | 7/24 çağrı merkezi ya da uygulama; şikâyetler en kısa sürede çözülür | FR-IN-02 (core yalnızca kayıt tutar) |
| 8(1)(c) | Veritabanı Türkiye'deki sunucularda olmalı ve İdare erişebilmeli | NFR-OPS-04 |
| 8(1)(ç) | Operatörün en az 250 kendi skuteri olmalı | Kıyı Mobilite'nin 1.000'lik filosu bu şartı karşılıyor |

**Doğrulanamayanlar:** sigorta, kayıt saklama süresi, gece kısıtlaması, ceza tutarları, U-Net web servisinin biçimi. Bunlar için kural yazılmaz. Gerektiğinde ayarla ya da takılabilir bir arayüzle karşılanır.

**Kapsama etkisi:** Yönetmelik **kaza ve şikâyet kaydı** istiyor (16(10)(ç), 16(19)). 01'de destek sistemi kapsam dışıydı; bu kararı değiştirmiyoruz. Yalnızca raporlamaya yetecek kadar bir **olay kaydı** yeteneği ekleniyor. Bu yeni yetenek **Y11** oldu (§3.11).

## 2. Paydaşlar

| Paydaş | Core'dan beklediği | Core'la nasıl etkileşir |
|---|---|---|
| **Sürücü** | Hızlı ve güvenilir kiralama, doğru ücret, ceza almamak | Mobil uygulama → core API |
| **Saha görevlisi** | Bugün hangi aracı, nerede, neden ele alacağını bilmek | Saha uygulaması → core API |
| **Operasyon sorumlusu** | Filoyu ve bölgeleri yönetmek, görev atamak, yasal süreleri kaçırmamak | Operasyon paneli → core API |
| **Destek / çağrı merkezi** | Bir yolculuğun ve aracın geçmişini görmek, ücret iadesi yapmak | Destek aracı → core API |
| **Belediye (UKOME) ve İdare (U-Net)** | Yasak bölgelere ve sürelere uyulması, verinin zamanında gelmesi | Core → U-Net web servisi; bölge verisi → core |
| **Ödeme sağlayıcısı** | Doğru ve tekrarlanmayan çağrılar | Core → sağlayıcı arayüzü |
| **Scooter (cihaz)** | Komutların bir kez ve doğru sırayla gelmesi | Cihaz ↔ MQTT ↔ core |
| **Core'u benimseyen geliştirici** | Anlaşılır sınırlar, takılabilir sağlayıcılar, belgelenmiş kararlar | Repo, dokümanlar, API |

Sonuncu paydaş bu projeye özgü. Core açık kaynak, ve onu benimseyecek bir başka geliştirici de bir kullanıcıdır.

## 3. Fonksiyonel gereksinimler

Biçim: *[rol] olarak [ne] istiyorum*. Gerekçe yazılmayanlar kendi kendini açıklıyor.

### 3.1 Kimlik ve hesap (Y1)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-ID-01 | Sürücü olarak kayıt olup giriş yapabilmeliyim; oturumum güvenli biçimde yenilenmeli | Temel |
| FR-ID-02 | Sürücü olarak sözleşmeyi elektronik onaylamalıyım; onayın hangi sözleşme sürümüne ve hangi zamana ait olduğu kaydedilmeli | Yasal |
| FR-ID-03 | 15 yaşından küçük bir kullanıcı kiralama yapamamalı. Yaş doğrulama sağlayıcısı takılabilir olmalı; sağlayıcı yoksa beyan edilen doğum tarihi kullanılır | Yasal |
| FR-ID-04 | Sürücü, saha görevlisi, operasyon ve destek rolleri ayrı yetkilerle çalışmalı | Temel |
| FR-ID-05 | Sürücü olarak hesabımı ve verilerimi silmeyi isteyebilmeliyim; yasal saklama gerektiren kayıtlar anonimleştirilir | Sonra |

### 3.2 Araç ve filo (Y2)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-FL-01 | Operasyon olarak araç (seri no, plaka, model, cihaz kimliği) kaydedip hizmetten çıkarabilmeliyim | Temel |
| FR-FL-02 | Her aracın yaşam döngüsü durumu (müsait, rezerve, yolculukta, hizmet dışı, bakımda, ulaşılamıyor...) tek bir yerde ve geçmişiyle tutulmalı | Temel |
| FR-FL-03 | Sürücü olarak yakınımdaki kiralanabilir araçları batarya ve menzil bilgisiyle görebilmeliyim | Temel |
| FR-FL-04 | Operasyon olarak tüm filonun son konumunu, bataryasını ve durumunu görebilmeliyim | Temel |
| FR-FL-05 | Bataryası eşiğin (varsayılan %20) altındaki araç kiralanabilir olmamalı ve hizmete verilememeli | Yasal |
| FR-FL-06 | Operasyon olarak ilçe başına aktif araç sayısını ve izinli bandı (%70–%130) görebilmeliyim; bandın dışına çıkılınca uyarı almalıyım | Yasal |

### 3.3 Cihaz iletişimi (Y3)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-DV-01 | Cihaz konum, batarya, hız ve kilit durumunu periyodik göndermeli; sistem bunu kaybetmeden almalı | Temel |
| FR-DV-02 | Sistem cihaza komut (kilit aç, kilitle, hız sınırı, sesli uyarı) gönderebilmeli; her komutun cevabı (onay, ret, zaman aşımı) bilinmeli | Temel |
| FR-DV-03 | Aynı komut cihaza birden fazla ulaşsa bile bir kez uygulanmalı | Temel |
| FR-DV-04 | Sistem cihazın bağlantısının koptuğunu ve geri geldiğini anlayabilmeli; çevrimdışı dönemin konumları geri geldiğinde boşluksuz alınabilmeli | Temel |
| FR-DV-05 | Cihaz devrilme ve darbe olayını bildirmeli; sistem bunu kaza adayı olarak kaydetmeli | Yasal |
| FR-DV-06 | Her cihaz yalnızca kendi kanalına yazabilmeli; kimliği doğrulanmayan cihaz bağlanamamalı | Temel |

### 3.4 Bölgeler ve kurallar (Y4)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-ZN-01 | Operasyon olarak belediyenin belirlediği bölgeleri (yasak, park yasağı, hız sınırlı, park alanı) içeri aktarıp güncelleyebilmeliyim; her yayın bir sürüm olmalı | Yasal |
| FR-ZN-02 | Sürücü olarak sürülemeyen ve park edilemeyen yerleri haritada görebilmeliyim | Yasal |
| FR-ZN-03 | Yolculuktaki araç hız sınırlı ya da yasak bölgeye **yaklaşınca** sesli uyarı vermeli, **girince** hızı kademeli olarak bölge sınırına (yasak bölgede 6 km/sa) düşürmeli; çıkınca sınır kalkmalı | Yasal |
| FR-ZN-04 | Bölge verisinin güncel sürümü U-Net ile paylaşılabilmeli | Yasal |
| FR-ZN-05 | Sürücü izinli olmayan bir yerde yolculuğu bitirememeli; red cevabı nedeni ve en yakın izinli alanı içermeli | Temel |
| FR-ZN-06 | GPS hatası yüzünden sınırdaki meşru bir bitiş reddedilmemeli; tolerans sınırlı ve ayarlanabilir olmalı | Temel |
| FR-ZN-07 | Operasyon olarak bir bölgeyi geçici olarak (başlangıç–bitiş zamanıyla) kapatabilmeliyim | Sonra |

### 3.5 Kiralama (Y5)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-RT-01 | Sürücü olarak bir aracı kiralayıp kilidini açabilmeliyim; kilit açılmazsa ücret alınmamalı | Temel |
| FR-RT-02 | Bir araç aynı anda tek kişiye, bir sürücü aynı anda tek araca kiralanabilmeli. Eşzamanlı isteklerde bile bu ihlal edilmemeli | Temel |
| FR-RT-03 | Ağ sorunu yüzünden tekrarlanan bir kiralama isteği ikinci bir kiralama yaratmamalı | Temel |
| FR-RT-04 | Sürücü olarak yolculuğu bitirebilmeliyim. Ücret, cihazın kilitlenme onayının gecikmesinden etkilenmemeli; bitiş anı bastığım andır | Temel |
| FR-RT-05 | Araç çevrimdışıyken bitirilen yolculuk kapanmalı ve ücretlendirilmeli; araç geri gelince kilitlenmeli | Temel |
| FR-RT-06 | Sürücü olarak bir aracı kısa süreliğine (varsayılan 10 dk) rezerve edebilmeliyim | Sonra |
| FR-RT-07 | Sürücü olarak yolculuk sırasında süreyi ve tahmini ücreti görebilmeliyim | Temel |
| FR-RT-08 | Destek olarak bir yolculuğu zorla bitirebilmeliyim (ör. sürücü uygulamaya erişemiyor) | Temel |

### 3.6 Fiyatlama ve ödeme (Y6)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-PY-01 | Operasyon olarak fiyat planı (kilit açma ücreti, dakika ücreti, para birimi) tanımlayabilmeliyim. Sürücü, kiralamayı başlattığı andaki fiyatı öder | Temel |
| FR-PY-02 | Kiralama başlamadan ödeme yönteminden ön provizyon alınmalı; kiralama başarısız olursa provizyon bırakılmalı | Temel |
| FR-PY-03 | Yolculuk bitince ücret hesaplanıp tahsil edilmeli, fatura üretilmeli | Temel |
| FR-PY-04 | Aynı tahsilat hiçbir koşulda iki kez yapılmamalı | Temel |
| FR-PY-05 | Destek olarak tam ya da kısmi iade yapabilmeliyim | Temel |
| FR-PY-06 | Tahsilat başarısız olursa borç kaydedilmeli ve borcu olan sürücü yeni kiralama yapamamalı | Temel |
| FR-PY-07 | Ödeme sağlayıcısı takılabilir olmalı; core sahte bir sağlayıcıyla tek başına çalışmalı | Temel |

### 3.7 Saha operasyonu (Y7)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-OP-01 | Operasyon olarak görev (batarya değişimi, bakım, toplama, yerleştirme, yeniden konumlama) oluşturup saha görevlisine atayabilmeliyim | Temel |
| FR-OP-02 | Saha görevlisi olarak bana atanan görevleri görebilmeli, üstlenebilmeli, tamamlayabilmeli ya da yapılamadı diye kapatabilmeliyim | Temel |
| FR-OP-03 | Görevdeki araç, görev süresince kiralanamamalı; görev bitince doğru duruma dönmeli (ör. batarya değişimi → müsait, bakım → hizmet dışı) | Temel |
| FR-OP-04 | Bazı olaylar otomatik görev üretmeli ve yasal bir **son tarih** taşımalı: düşük batarya, uygunsuz park (2 saat), izinli alan dışı (48 saat), uzun süre ulaşılamayan araç | Yasal |
| FR-OP-05 | Operasyon olarak son tarihi yaklaşan ve geçen görevleri görebilmeliyim | Yasal |
| FR-OP-06 | Saha görevlisi olarak aracı kilitleyip açabilmeli ve sesli uyarı ile bulabilmeliyim | Temel |

### 3.8 Resmî veri paylaşımı (Y8)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-RP-01 | Konum verisi U-Net'e yönetmelikteki sıklıkta gönderilmeli: yolculukta 3 dakikada bir, bitişten sonra 10 dakika içinde, yolculuk dışında her konum değişiminde | Yasal |
| FR-RP-02 | U-Net servisine ulaşılamazsa veri kaybolmamalı, servis geri gelince gönderilmeli; gecikmeler izlenebilmeli | Yasal |
| FR-RP-03 | Aylık kaza ve şikâyet raporu üretilebilmeli | Yasal |
| FR-RP-04 | U-Net biçimi henüz belli olmadığı için gönderim takılabilir olmalı. Referans olarak MDS kullanılmalı | Yasal |

### 3.9 Bildirimler (Y9)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-NT-01 | Sürücü olarak fatura, başarısız ödeme ve uzun bağlantı kopması bildirimlerini almalıyım | Temel |
| FR-NT-02 | Operasyon olarak son tarihi yaklaşan görevler ve filo bandı ihlalleri için uyarı almalıyım | Yasal |
| FR-NT-03 | Kanal sağlayıcısı (e-posta, SMS, push) takılabilir olmalı | Temel |

### 3.10 Açık veri (Y10)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-GB-01 | Kiralanabilir araçlar ve bölge kuralları GBFS v3 biçiminde herkese açık yayınlanmalı | Sonra |

### 3.11 Olay kaydı (Y11, yeni)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-IN-01 | Destek ya da sistem olarak kaza, hasar ve şikâyet kaydı açabilmeliyim; kayıt araca, yolculuğa ve sürücüye bağlanmalı | Yasal |
| FR-IN-02 | Destek olarak kaydın durumunu (açık, çözüldü) güncelleyebilmeliyim. Bilet sistemi değil, yalnızca raporlama ve geçmiş için gereken kayıt | Yasal |

## 4. Kapasite tahmini

Bu sayılar Kıyı Mobilite'nin profilinden türetilmiş varsayımlardır, ölçüm değildir. Fonksiyonel olmayan gereksinimler bu sayılara dayanır.

| Büyüklük | Açılış | 1. yıl sonu | Varsayım |
|---|---|---|---|
| Filo | 1.000 | 3.000 | 01-vision |
| Kayıtlı sürücü | 20.000 | 150.000 | — |
| Araç başına günlük yolculuk | 3 | 4 | Varsayım (kaynaksız); yük testinde parametre olarak değiştirilebilir |
| Günlük yolculuk | 3.000 | 12.000 | filo × yolculuk |
| En yoğun saatteki yolculuk | 450 | 1.800 | Günlük yolculuğun ~%15'i |
| Eşzamanlı yolculuk (yoğun saat) | ~90 | ~360 | Ortalama yolculuk 12 dk |
| Cihaz mesajı / sn (ortalama) | ~35 | ~120 | Yolculukta 5 sn'de bir, parkta 60 sn'de bir rapor |
| Telemetri satırı / gün | ~3 milyon | ~10 milyon | mesaj/sn × 86.400 |
| U-Net konum gönderimi / gün | ~0,5 milyon | ~2 milyon | Yolculukta 3 dk'da bir + park hareketleri |

**Tasarım payı:** Sistem 1. yıl sonu değerlerinin **10 katını** (≈1.200 cihaz mesajı/sn, ≈3.600 eşzamanlı yolculuk) karşılayacak şekilde tasarlanır ve bu yük testle gösterilir. Bu ölçek tek bir PostgreSQL ve tek bir mesaj aracısıyla rahatça karşılanır. Bu bulgu, 4. aşamada dağıtık veritabanı ya da mikroservis gibi kararların **gerekmediğini** gösteren bir girdidir.

## 5. Fonksiyonel olmayan gereksinimler

| Kimlik | Gereksinim | Ölçüt | Gerekçe |
|---|---|---|---|
| NFR-PERF-01 | Kilit açma, istekten cihaz onayına kadar hızlı olmalı | p95 < 3 sn (cihaz gecikmesi dahil); sistemin kendi payı p95 < 500 ms | Sürücü scooter'ın başında bekliyor |
| NFR-PERF-02 | Okuma uç noktaları (yakındaki araçlar, kiralama durumu) | p95 < 200 ms, tasarım payı yükünde | — |
| NFR-PERF-03 | Cihaz mesajının işlenip son duruma yansıması | p95 < 2 sn | Bölge uyarısının (FR-ZN-03) gecikmesi buna bağlı |
| NFR-AVL-01 | Yolculuk bitirme ve kilit açma | Aylık %99,9 | Bitiremeyen sürücü para ödemeye devam eder |
| NFR-AVL-02 | Bir bileşenin geçici kesintisi (mesaj aracısı, U-Net, ödeme sağlayıcısı) | Veri kaybı yok; kesinti bitince iş kaldığı yerden devam eder | FR-RP-02, FR-PY-04 |
| NFR-CON-01 | Çift kiralama, çift tahsilat, kaybolan ya da iki kez işlenen olay | Yük altında **sıfır**, testle gösterilir | FR-RT-02, FR-PY-04 |
| NFR-CON-02 | Cihaz mesajları tekrar edebilir, sırası bozulabilir | Sonuç, varış sırasına değil cihazın sırasına göre belirlenir | FR-DV-01 |
| NFR-SEC-01 | Kimlik doğrulama ve yetkilendirme | Her uç nokta rolle korunur; sürücü yalnızca kendi verisini görür | FR-ID-04 |
| NFR-SEC-02 | Cihaz güvenliği | Cihaz başına kimlik bilgisi, kanal bazlı erişim kontrolü | FR-DV-06 |
| NFR-SEC-03 | Kişisel veri (T.C. kimlik no, konum geçmişi) | KVKK'ya uygun saklama; T.C. kimlik no şifreli saklanır; loglarda kişisel veri yok | Yönetmelik 15(3), KVKK |
| NFR-OBS-01 | Gözlemlenebilirlik | Bir kiralamanın HTTP → mesajlaşma → cihaz → onay yolu tek bir izde görülür; yasal sürelerin (2 saat, 48 saat, U-Net gecikmesi) metriği ve alarmı vardır | Sürelerin kaçırılması ceza demek |
| NFR-OPS-01 | Kurulum | Tek komutla yerel ortam, simülatörle demo | Başarı ölçütü 2 (01 §5) |
| NFR-OPS-02 | Saklama | Ham telemetri ve yasal kayıtların saklama süreleri ayarlanabilir; varsayılanlar 4. aşamada karara bağlanır | Yasal süre doğrulanamadı |
| NFR-OPS-03 | Sağlayıcı bağımsızlığı | Ödeme, bildirim, yaş doğrulama ve U-Net için arayüz + sahte uygulama | 01 §6 ilke 3 |
| NFR-OPS-04 | Veri yerleşimi | Veritabanı Türkiye'de barındırılabilir olmalı; core herhangi bir yabancı buluta bağımlı olmamalı | Yönetmelik 8(1)(c) |
| NFR-MNT-01 | Değiştirilebilirlik | Modül sınırları otomatik testle korunur; her mimari karar ADR'dir | 01 §5 ölçüt 1 |

## 6. Sonraki aşamaya açık sorular

| Soru | Aşama |
|---|---|
| Bölgeye yaklaşma uyarısı ve kademeli yavaşlama cihazda mı (bölgeler cihaza indirilir), sunucuda mı (her mesajda değerlendirilir), yoksa ikisi birden mi? NFR-PERF-03 ve bağlantı kopması bu kararı etkiler | 4 |
| Görevler hangi olaylardan otomatik üretilir, aynı araç için çakışan görevler nasıl birleştirilir? | 3 |
| Araç durumunun sahibi kim: filo mu, kiralama mı, saha operasyonu mu? Üçü de durumu değiştirmek istiyor | 3 |
| Saklama süreleri ve KVKK silme isteğiyle yasal saklamanın çatışması | 4 |
| Resmî metin: madde numaralarının mevzuat.gov.tr ile karşılaştırılması | Kod yazılmadan önce |

## Kaynaklar
- [Resmî Gazete 33095, 2 Aralık 2025 — Elektrikli Skuter Yönetmeliğinde Değişiklik](https://www.resmigazete.gov.tr/eskiler/2025/12/20251202-3.htm)
- [Elektrikli Skuter Yönetmeliği — Lexpera konsolide metin](https://www.lexpera.com.tr/mevzuat/yonetmelikler/elektrikli-skuter-yonetmeligi)
