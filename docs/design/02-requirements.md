# 02 — Paydaşlar ve gereksinimler

**Aşama:** 2/5 (Vizyon → **Gereksinimler** → Alan modelleme → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Onaylandı (2026-12-14); inceleme bulgularıyla güncellendi (2026-12-15, [review-01-04.md](review-01-04.md))
**Girdi:** [01-vision.md](01-vision.md)

Bu doküman *ne* gerektiğini yazar, *nasıl* yapılacağını yazmaz. Her gereksinimin bir kimliği var (`FR-…`, `NFR-…`). Sonraki aşamalardaki her modül, olay ve karar bu kimliklere bağlanır. Bağlanamayan bir şey core'a girmez.

Öncelik etiketleri:
- **Yasal:** Yönetmelik istiyor. Olmazsa Kıyı Mobilite faaliyet gösteremez.
- **Temel:** Yasal değil ama bu yetenek olmadan operatör ilk gün çalışamaz.
- **Sonra:** Core'a ait, fakat ilk sürüm onsuz da çalışır.

Türkiye'ye özgü olan her gereksinim **[TR]** ile işaretli. Bunlar Türkiye mevzuat profilinin içindedir (01 §3, NFR-MNT-02).

---

## 1. Mevzuat: doğrulanmış girdiler

**Kaynak notu:** Resmî konsolide metin (mevzuat.gov.tr) açılamadı. Okunan metinler şunlar:
- 2 Aralık 2025 tarihli değişiklik (Resmî Gazete 33095), resmî metin.
- Lexpera konsolide metni ("Sürüm 3"), resmî değil. 1.–21. maddeler tam okundu, sonrası yalnızca özetten.

Madde numaraları kod yazılmadan önce resmî metinle bir kez daha karşılaştırılmalı (04 §11). Sayısal eşiklerin hepsi ayardan gelir, koda gömülmez.

| Madde | Hüküm | Core'a etkisi |
|---|---|---|
| 4(1)(c) | Skuter en fazla 25 km/sa | Varsayılan azami hız ayarı |
| 16(9) | 15 yaşını bitirmemiş olana hizmet verilemez | FR-ID-03 |
| 15(1)–(3) | Kullanıcı sözleşmesi zorunlu, elektronik olabilir. Sözleşmede ad, soyad, cinsiyet ve T.C. kimlik no (yabancılar için uyruk ve pasaport no) bulunur | FR-ID-02, FR-RP-05, NFR-SEC-03 |
| 12(1), 12(3) | Yasak bölgeleri ve park/şarj alanlarını UKOME ya da il trafik komisyonu belirler. Bölge hız sınırları da onlardan gelir, en fazla 25 km/sa | FR-ZN-01 (bölge verisi dışarıdan gelir) |
| 16(10) | Yasak bölgeler ve hız sınırları için coğrafi çitleme uygulanır. Bölgeye yaklaşınca sesli uyarı verilir. Bölgeye girince hız kademeli olarak **6 km/sa**'e düşürülür. Devrilmede telefonla iletişim kurulur ve kaza verisi kaydedilir. Çitleme verisi U-Net üzerinden İdare ile paylaşılır | FR-ZN-03, FR-ZN-04, FR-DV-05, FR-IN-03, FR-IN-04 |
| 16(12)(g) | Uygulamada sürülemeyen ve park edilemeyen yerlerin haritası gösterilir | FR-ZN-02 |
| 16(13) | Yaya ve trafik akışını engelleyecek şekilde park edilmiş skuter **2 saat içinde** toplanır | FR-OP-04 |
| 16(1) | Skuter yalnızca izinli alanda çalıştırılır; izinli alan dışındaki skuter **48 saat içinde** geri getirilir | FR-ZN-01 (hizmet alanı), FR-OP-04 |
| 16(17) | Skuter en az **%20 şarjla** hizmete verilir | FR-FL-05 |
| 16(11) | İlçedeki filo, izin verilen sayının %70–%130'u arasında tutulur; Kasım–Şubat arası alt sınır %40 | FR-FL-06 |
| 16(2) | Seri no ya da plaka, konum ve **sözleşme verisi** U-Net'e gönderilir. Sıklık: yolculukta **3 dakikada bir**, yolculuk bitince **10 dakika içinde**, yolculuk dışında her konum değişiminde. Biçim, İdare'nin belirleyeceği bir web servisi | FR-RP-01, FR-RP-02, FR-RP-05 |
| 16(19) | Kaza ve şikâyetler aylık olarak U-Net'e raporlanır | FR-RP-03, FR-IN-01 |
| 16(12) | 7/24 çağrı merkezi ya da uygulama; şikâyetler en kısa sürede çözülür | FR-IN-02 (core yalnızca kayıt tutar) |
| 8(1)(c) | Veritabanı Türkiye'deki sunucularda olmalı ve İdare erişebilmeli | NFR-OPS-04 |
| 8(1)(ç) | Operatörün en az 250 kendi skuteri olmalı | Kıyı Mobilite'nin 1.000'lik filosu bu şartı karşılıyor |

**Doğrulanamayanlar:** sigorta, kayıt saklama süresi, gece kısıtlaması, ceza tutarları, U-Net web servisinin biçimi, e-Arşiv fatura zorunluluğunun ayrıntısı. Bunlar için kural yazılmaz. Gerektiğinde ayar ya da takılabilir bir arayüzle karşılanır ve 04 §11 risk listesinde izlenir.

## 2. Paydaşlar

| Paydaş | Core'dan beklediği | Core'la nasıl etkileşir |
|---|---|---|
| **Sürücü** | Hızlı ve güvenilir kiralama, doğru ücret, ceza almamak | Mobil uygulama → core API |
| **Saha görevlisi** | Bugün hangi aracı, nerede, neden ele alacağını bilmek | Saha uygulaması → core API |
| **Operasyon sorumlusu** | Filoyu ve bölgeleri yönetmek, görev atamak, yasal süreleri kaçırmamak | Operasyon paneli → core API |
| **Destek / çağrı merkezi** | Bir yolculuğun ve aracın geçmişini görmek, kaza ve şikâyet kaydetmek, iade yapmak | Destek aracı → core API |
| **Belediye (UKOME) ve İdare (U-Net)** | Yasak bölgelere ve sürelere uyulması, verinin zamanında gelmesi | Core → U-Net web servisi; bölge verisi → core |
| **Ödeme ve e-fatura sağlayıcısı** | Doğru ve tekrarlanmayan çağrılar | Core → sağlayıcı arayüzü |
| **Scooter (cihaz)** | Komutların doğru ve bir kez uygulanması | Cihaz ↔ MQTT ↔ core |
| **Core'u benimseyen geliştirici** | Anlaşılır sınırlar, takılabilir sağlayıcılar, ülke kurallarının ayrık olması, belgelenmiş kararlar | Repo, dokümanlar, API |

Sonuncu paydaş bu projeye özgü. Core açık kaynak, ve onu benimseyecek bir başka geliştirici de bir kullanıcıdır. Ondan doğan gereksinimler: NFR-OPS-03, NFR-MNT-01, NFR-MNT-02.

## 3. Fonksiyonel gereksinimler

Biçim: *[rol] olarak [ne] istiyorum*.

### 3.1 Hesap ve oturum (Y1)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-ID-01 | Sürücü olarak kayıt olup giriş yapabilmeliyim; oturumum güvenli biçimde yenilenmeli | Temel |
| FR-ID-02 | Sürücü olarak sözleşmeyi elektronik onaylamalıyım; onayın hangi sözleşme sürümüne ve hangi zamana ait olduğu kaydedilmeli. [TR] Sözleşme verisi (ad, soyad, cinsiyet, T.C. kimlik no ya da uyruk + pasaport no) toplanmalı | Yasal |
| FR-ID-03 | Yaş sınırının (Türkiye profilinde 15) altındaki kullanıcı kiralama yapamamalı. Yaş doğrulama sağlayıcısı takılabilir olmalı; sağlayıcı yoksa beyan edilen doğum tarihi kullanılır | Yasal |
| FR-ID-04 | Sürücü, saha görevlisi, operasyon ve destek rolleri ayrı yetkilerle çalışmalı | Temel |
| FR-ID-05 | Sürücü olarak hesabımı ve verilerimi silmeyi isteyebilmeliyim; yasal saklama gerektiren kayıtlar anonimleştirilir | Sonra |
| FR-ID-06 | Sürücünün doğrulanmış bir telefon numarası olmalı; numara olmadan kiralama yapılamaz | Yasal (16(10)(ç): devrilmede telefonla iletişim) |
| FR-ID-07 | Sürücünün kiralamaya uygunluğu tek yerde hesaplanmalı: sözleşme onaylı + yaş uygun + telefon doğrulanmış + geçerli ödeme yöntemi + açık borç yok | Temel |

### 3.2 Araç ve filo (Y2)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-FL-01 | Operasyon olarak araç (seri no, plaka, model) kaydedip hizmetten çıkarabilmeliyim; araca bir cihaz eşleyip cihazı değiştirebilmeliyim | Temel |
| FR-FL-02 | Her aracın durumu (müsait, rezerve, yolculukta, hizmet dışı, bakımda, ulaşılamıyor...) tek bir görünümde ve **geçmişiyle** tutulmalı | Temel |
| FR-FL-03 | Sürücü olarak yakınımdaki kiralanabilir araçları batarya ve menzil bilgisiyle görebilmeliyim | Temel |
| FR-FL-04 | Operasyon olarak tüm filonun son konumunu, bataryasını, kilit ve bağlantı durumunu görebilmeliyim | Temel |
| FR-FL-05 | Bataryası eşiğin (varsayılan %20) altındaki araç kiralanabilir olmamalı ve hizmete verilememeli | Yasal |
| FR-FL-06 | [TR] Operasyon olarak ilçe başına sahadaki araç sayısını ve izinli bandı görebilmeliyim; bandın dışına çıkılınca uyarı almalıyım. Sayılan araç: hizmette ve depoda olmayan araç. Bant: izinli sayının %70–%130'u; Kasım–Şubat alt sınırı %40 | Yasal |

### 3.3 Cihaz iletişimi (Y3)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-DV-01 | Cihaz konum (doğrulukla), batarya, hız ve kilit durumunu göndermeli: yolculukta periyodik; park hâlinde hareketle tetiklenen rapor + seyrek bir yaşam sinyali. Sistem bunu kaybetmeden almalı | Temel |
| FR-DV-02 | Sistem cihaza komut (kilit aç, kilitle, hız sınırı, sesli uyarı, konum iste, bölge seti) gönderebilmeli; her komutun cevabı (onay, ret ve nedeni, zaman aşımı) bilinmeli | Temel |
| FR-DV-03 | Aynı komut cihaza birden fazla ulaşsa bile bir kez uygulanmalı | Temel |
| FR-DV-04 | Sistem cihazın bağlantısının koptuğunu ve geri geldiğini anlayabilmeli; çevrimdışı dönemin konumları geri geldiğinde boşluksuz alınabilmeli | Temel |
| FR-DV-05 | Cihaz devrilme ve darbe olayını bildirmeli; sistem bunun yolculuk sırasında mı park hâlinde mi olduğunu ayırmalı | Yasal |
| FR-DV-06 | Her cihaz yalnızca kendi kanalına yazabilmeli; kimliği doğrulanmayan cihaz bağlanamamalı; bir cihazın kimlik bilgisi iptal edilebilmeli | Temel |
| FR-DV-07 | Hareket eden araca kilit komutu uygulanmamalı; cihaz "hareket ediyor" diye reddetmeli, sistem araç durunca yeniden denemeli | Temel |

### 3.4 Bölgeler ve kurallar (Y4)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-ZN-01 | Operasyon olarak belediyenin belirlediği bölgeleri içeri aktarıp güncelleyebilmeliyim. Bölge türleri: **hizmet alanı**, yasak bölge, park yasağı, hız sınırlı bölge, park alanı. İçe aktarma biçimi GeoJSON; her yayın bir sürüm olmalı | Yasal |
| FR-ZN-02 | Sürücü olarak sürülemeyen ve park edilemeyen yerleri haritada görebilmeliyim | Yasal |
| FR-ZN-03 | Yolculuktaki araç hız sınırlı ya da yasak bölgeye **yaklaşınca** sesli uyarı vermeli, **girince** hızı kademeli olarak bölge sınırına (yasak bölgede 6 km/sa) düşürmeli; çıkınca sınır kalkmalı. Bağlantı yokken de çalışmalı | Yasal |
| FR-ZN-04 | [TR] Bölge verisinin güncel sürümü U-Net ile paylaşılabilmeli | Yasal |
| FR-ZN-05 | Sürücü izinli olmayan bir yerde yolculuğu bitirememeli; red cevabı nedeni ve en yakın izinli alanı (metre cinsinden uzaklıkla) içermeli | Temel |
| FR-ZN-06 | GPS hatası yüzünden sınırdaki meşru bir bitiş reddedilmemeli; tolerans metre cinsinden, sınırlı ve ayarlanabilir olmalı | Temel |
| FR-ZN-07 | Operasyon olarak bir bölgeyi geçici olarak (başlangıç–bitiş zamanıyla) kapatabilmeliyim | Temel |
| FR-ZN-08 | İlçe sınırları ve ilçe başına izinli araç sayısı tutulabilmeli (FR-FL-06'nın girdisi) | Yasal [TR] |

### 3.5 Kiralama (Y5)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-RT-01 | Sürücü olarak bir aracı kiralayıp kilidini açabilmeliyim; kilit açılmazsa ücret alınmamalı | Temel |
| FR-RT-02 | Bir araç aynı anda tek bir sahibe (kiralama ya da saha görevi), bir sürücü aynı anda tek araca ait olabilmeli. Eşzamanlı isteklerde bile bu ihlal edilmemeli | Temel |
| FR-RT-03 | Ağ sorunu yüzünden tekrarlanan bir kiralama isteği ikinci bir kiralama yaratmamalı ve ilk isteğin sonucunu almalı | Temel |
| FR-RT-04 | Sürücü olarak yolculuğu bitirebilmeliyim. Ücret, cihazın kilitlenme onayının gecikmesinden etkilenmemeli; bitiş anı bastığım andır | Temel |
| FR-RT-05 | Araç çevrimdışıyken bitirilen yolculuk kapanmalı ve ücretlendirilmeli; araç geri gelince kilitlenmeli | Temel |
| FR-RT-06 | Sürücü olarak bir aracı kısa süreliğine (varsayılan 10 dk) rezerve edebilmeliyim | Sonra |
| FR-RT-07 | Sürücü olarak yolculuk sırasında süreyi ve tahmini ücreti görebilmeliyim | Temel |
| FR-RT-08 | Destek olarak bir yolculuğu zorla bitirebilmeliyim. Bitiş anını adaylar arasından seçerim (bitir'e basılan an, son hareket, kilitlenme, şimdi); seçim ve nedeni kayda geçer | Temel |
| FR-RT-09 | Aracın son konumu eskiyse (eşik ayarlanabilir) bitiş kontrolünden önce cihazdan anlık konum istenmeli. Kısa bekleme süresinde taze konum gelmezse bitişe izin verilmeli, yolculuk "konum doğrulanamadı" diye işaretlenmeli ve araç için kontrol görevi açılmalı | Temel |
| FR-RT-10 | Bitişten sonra araç hareket ederse (geri gelen konumlarda görülürse) operasyon uyarılmalı ve bir vaka açılmalı. Otomatik ek ücret alınmaz | Temel |
| FR-RT-11 | Yolculuk kapanırken güzergâh özeti (sadeleştirilmiş çizgi) ve mesafe yolculuk kaydına yazılmalı | Temel |

### 3.6 Fiyatlama ve ödeme (Y6)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-PY-01 | Operasyon olarak fiyat planı tanımlayabilmeliyim: kilit açma ücreti, dakika ücreti, para birimi, vergi oranı (fiyatlar vergi dahil), dakika yuvarlama kuralı (varsayılan "başlayan dakika") | Temel |
| FR-PY-02 | Kiralama başlamadan ödeme yönteminden ön provizyon alınmalı; kiralama başarısız olursa provizyon bırakılmalı | Temel |
| FR-PY-03 | Yolculuk bitince ücret hesaplanıp tahsil edilmeli, fatura üretilmeli | Temel |
| FR-PY-04 | Aynı tahsilat hiçbir koşulda iki kez yapılmamalı. Sağlayıcı zaman aşımına düşerse işlem yeniden denenmeden önce durumu sorgulanmalı | Temel |
| FR-PY-05 | Destek olarak tam ya da kısmi iade yapabilmeliyim | Temel |
| FR-PY-06 | Tahsilat başarısız olursa borç kaydedilmeli; borcu olan sürücü yeni kiralama yapamamalı | Temel |
| FR-PY-07 | Ödeme sağlayıcısı takılabilir olmalı; core sahte bir sağlayıcıyla tek başına çalışmalı | Temel |
| FR-PY-08 | Sürücü olarak ödeme yöntemi ekleyip silebilmeliyim. Kart verisi core'a hiç girmez; yalnızca sağlayıcının verdiği token saklanır | Temel |
| FR-PY-09 | Yolculuğun ücreti provizyona yaklaşınca ek provizyon alınmalı. Ek provizyon alınamazsa yolculuk sürer, fark tahsilatta denenir, alınamayan kısım borç olur | Temel |
| FR-PY-10 | Fiyat planları yürürlük tarihiyle sürümlenmeli; kiralama, istendiği andaki sürümle ücretlenir | Temel |
| FR-PY-11 | [TR] Fatura, takılabilir bir e-fatura/e-Arşiv sağlayıcısı üzerinden kesilmeli (ayrıntısı doğrulanacak) | Yasal |

### 3.7 Saha operasyonu (Y7)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-OP-01 | Operasyon olarak görev (batarya değişimi, bakım, toplama, yerleştirme, yeniden konumlama, kontrol) oluşturup saha görevlisine atayabilmeliyim | Temel |
| FR-OP-02 | Saha görevlisi olarak bana atanan görevleri görebilmeli, üstlenebilmeli, tamamlayabilmeli ya da yapılamadı diye kapatabilmeliyim | Temel |
| FR-OP-03 | Görevdeki araç, görev süresince kiralanamamalı. Görev bitince tahsisin bırakılması ve aracın yeni hizmet durumu (ör. batarya değişimi → hizmette, bakım → bakımda) **tek adımda** olmalı | Temel |
| FR-OP-04 | Bazı olaylar otomatik görev üretmeli ve son tarih taşımalı: düşük batarya, uygunsuz park ([TR] 2 saat), hizmet alanı dışı ([TR] 48 saat), uzun süre ulaşılamayan araç, doğrulanamayan bitiş konumu, kaza | Yasal |
| FR-OP-05 | Operasyon olarak son tarihi yaklaşan ve geçen görevleri görebilmeliyim | Yasal |
| FR-OP-06 | Saha görevlisi olarak bir aracın kilidini yalnızca o araç bana tahsis edilmişken açabilmeliyim; sesli uyarı ile aracı bulabilmeliyim | Temel |
| FR-OP-07 | Otomatik açılan görev, tetikleyen koşul ortadan kalkınca kendiliğinden "geçersiz" diye kapanmalı; tahsis aldıysa bırakmalı | Temel |

### 3.8 Resmî veri paylaşımı (Y8)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-RP-01 | [TR] Konum verisi U-Net'e yönetmelikteki sıklıkta gönderilmeli: yolculukta 3 dakikada bir, bitişten sonra 10 dakika içinde, yolculuk dışında konum değiştikçe (değişim eşiği ayarlanabilir) | Yasal |
| FR-RP-02 | U-Net servisine ulaşılamazsa veri kaybolmamalı, servis geri gelince gönderilmeli; gecikmeler izlenmeli | Yasal |
| FR-RP-03 | [TR] Aylık kaza ve şikâyet raporu üretilebilmeli | Yasal |
| FR-RP-04 | U-Net biçimi henüz belli olmadığı için gönderim takılabilir olmalı. Alan adları için referans MDS (Provider) | Yasal |
| FR-RP-05 | [TR] Kiralamaya ait sözleşme verisi (FR-ID-02) U-Net'e gönderilebilmeli; her erişim denetim kaydına yazılmalı | Yasal |
| FR-RP-06 | Hız sınırlı ve yasak bölgelerdeki ihlaller (sunucunun tespit ettiği) kaydedilmeli ve raporlanabilmeli | Yasal |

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

### 3.11 Vaka kaydı (Y11)
| Kimlik | Gereksinim | Öncelik |
|---|---|---|
| FR-IN-01 | Destek ya da sistem olarak kaza, hasar, şikâyet (uygunsuz park dahil) kaydı açabilmeliyim; kayıt araca, yolculuğa ve sürücüye bağlanmalı | Yasal |
| FR-IN-02 | Destek olarak kaydın durumunu (açık, çözüldü) güncelleyebilmeliyim. Bilet sistemi değil, yalnızca raporlama ve geçmiş için gereken kayıt | Yasal |
| FR-IN-03 | Yolculuk sırasında devrilme olunca destek **anında** uyarılmalı, sürücünün telefon numarasıyla birlikte | Yasal |
| FR-IN-04 | Kaza kaydına, olay anının etrafındaki telemetri penceresi (varsayılan ±2 dk) kopyalanmalı; ham telemetri silinse de kalmalı | Yasal |

## 4. Kapasite varsayımları

Bu sayılar Kıyı Mobilite'nin profilinden türetilmiş **yazılı varsayımlardır**, ölçüm değildir. Fonksiyonel olmayan gereksinimler bu sayılara dayanır ve yük testinde sınanır.

**Cihaz raporlama varsayımı:** Yolculukta 5 sn'de bir rapor. Park hâlinde hareket olunca rapor, ayrıca 5 dk'da bir yaşam sinyali.

| Büyüklük | Açılış | 1. yıl sonu | Varsayım |
|---|---|---|---|
| Filo | 1.000 | 3.000 | 01 §2 |
| Kayıtlı sürücü | 20.000 | 150.000 | — |
| Araç başına günlük yolculuk | 3 | 4 | Varsayım (kaynaksız); yük testinde parametre |
| Günlük yolculuk | 3.000 | 12.000 | filo × yolculuk |
| En yoğun saatteki yolculuk | 450 | 1.800 | Günlük yolculuğun ~%15'i |
| Eşzamanlı yolculuk (yoğun saat) | ~90 | ~360 | Ortalama yolculuk 12 dk |
| Cihaz mesajı / sn, **yoğun saat** | ~21 | ~81 | Yolculuk 0,2 msg/sn; park 1/300 msg/sn |
| Cihaz mesajı / sn, **gün ortalaması** | ~8 | ~30 | — |
| Telemetri satırı / gün | ~0,7 milyon | ~2,6 milyon | — |
| U-Net konum gönderimi / gün | ~17 bin | ~66 bin | Yolculuk 3 dk'da bir + bitiş + araç başına günde ~2 park hareketi |

**Tasarım payı:** Sistem 1. yıl sonu yoğun saat değerlerinin **10 katını** karşılayacak şekilde tasarlanır ve bu yük testle gösterilir: ≈1.000 cihaz mesajı/sn, ≈3.600 eşzamanlı yolculuk. Bu ölçek tek bir PostgreSQL ve tek bir mesaj aracısıyla karşılanır. Bu bulgu, 4. aşamada dağıtık veritabanı ya da mikroservis gibi kararların **gerekmediğini** gösteren bir girdidir.

## 5. Fonksiyonel olmayan gereksinimler

| Kimlik | Gereksinim | Ölçüt | Gerekçe |
|---|---|---|---|
| NFR-PERF-01 | Kilit açma, istekten yolculuğun başlamasına kadar | Uçtan uca p95 < 3 sn. Bütçe: **sistem** (dış çağrılar hariç, olay aktarımları dahil) p95 < 500 ms · **ödeme sağlayıcısı** p95 < 1,5 sn · **cihaz gidiş-dönüş** p95 < 1 sn. Her parça ayrı ölçülür | Sürücü scooter'ın başında bekliyor |
| NFR-PERF-02 | Okuma uç noktaları (yakındaki araçlar, kiralama durumu) | p95 < 200 ms, tasarım payı yükünde | — |
| NFR-PERF-03 | Cihaz mesajının işlenip son duruma yansıması | p95 < 2 sn | Sunucu tarafı bölge denetimi buna bağlı |
| NFR-AVL-01 | Yolculuk bitirme ve kilit açma | %99,9 aylık, **core bileşenleri için tasarım hedefi**: dış sağlayıcılar hariç. Bu projede ölçülmez; tek arıza noktaları ve çözümleri 04 ADR-013'te yazılıdır | Bitiremeyen sürücü para ödemeye devam eder |
| NFR-AVL-02 | Bir bileşenin geçici kesintisi (mesaj aracısı, U-Net, ödeme sağlayıcısı) | İş verisi kaybı yok; kesinti bitince iş kaldığı yerden devam eder | FR-RP-02, FR-PY-04 |
| NFR-AVL-03 | Veritabanı kaybı | RPO ≤ 5 dk, RTO ≤ 1 saat (operatörün üretim ortamı için hedef; yedekleme yöntemi 04 ADR-013) | — |
| NFR-CON-01 | Çift tahsis, çift tahsilat, kaybolan ya da iki kez etkisi uygulanan iş olayı | Yük altında **sıfır**, testle gösterilir | FR-RT-02, FR-PY-04 |
| NFR-CON-02 | Cihaz mesajları tekrar edebilir, sırası bozulabilir | Sonuç, varış sırasına değil cihazın sırasına `(epoch, seq)` göre belirlenir | FR-DV-01 |
| NFR-SEC-01 | Kimlik doğrulama ve yetkilendirme | Açık veri (GBFS) dışındaki her uç nokta rolle korunur; sürücü yalnızca kendi verisini görür | FR-ID-04 |
| NFR-SEC-02 | Cihaz güvenliği | Cihaz başına kimlik bilgisi, kanal bazlı erişim kontrolü, iptal | FR-DV-06 |
| NFR-SEC-03 | Kişisel veri (T.C. kimlik no, telefon, konum geçmişi) | KVKK'ya uygun işleme ve periyodik imha; T.C. kimlik no uygulama katmanında şifreli; loglarda kişisel veri yok; hassas veriye her erişim denetim kaydında | Yönetmelik 15(3), KVKK |
| NFR-OBS-01 | Gözlemlenebilirlik | Bir kiralamanın HTTP → olay → cihaz → onay yolu tek bir izde görülür; yasal sürelerin (2 saat, 48 saat, U-Net gecikmesi, filo bandı) metriği ve alarmı vardır | Sürelerin kaçırılması ceza demek |
| NFR-OPS-01 | Kurulum | Tek komutla yerel ortam, simülatörle demo | 01 §5 ölçüt 2 |
| NFR-OPS-02 | Saklama | Veri sınıfına göre ayrı saklama süresi; süresi dolan kişisel veri otomatik anonimleştirilir ya da silinir (04 ADR-012) | KVKK periyodik imha |
| NFR-OPS-03 | Sağlayıcı bağımsızlığı | Ödeme, e-fatura, bildirim, yaş doğrulama ve U-Net için arayüz + sahte uygulama; oturum açma için OIDC standardı | 01 §6 ilke 3 |
| NFR-OPS-04 | Veri yerleşimi | Bütün bileşenler kendi sunucunda barındırılabilir; core herhangi bir yabancı buluta bağımlı değil | Yönetmelik 8(1)(c) |
| NFR-OPS-05 | Zaman | Zaman UTC saklanır. Yasal ve ticari dönemler (aylık rapor, mevsimsel bant, fatura dönemi) Europe/Istanbul takvimine göre hesaplanır | Ay sınırı Türkiye saatine göre |
| NFR-MNT-01 | Değiştirilebilirlik | Modül sınırları otomatik testle korunur; her mimari karar ADR'dir | 01 §5 ölçüt 1 |
| NFR-MNT-02 | Mevzuat profili | Ülkeye özgü kurallar ([TR] işaretliler) ayar ve adaptörlerle profile ayrılır; yeni profil core'u değiştirmeden eklenebilir | 01 §3 üçüncü ilke |

## 6. Sonraki aşamaya açık sorular

Bu sorular 3. ve 4. aşamada cevaplandı; açık kalan riskler 04 §11'de.

## Kaynaklar
- [Resmî Gazete 33095, 2 Aralık 2025 — Elektrikli Skuter Yönetmeliğinde Değişiklik](https://www.resmigazete.gov.tr/eskiler/2025/12/20251202-3.htm)
- [Elektrikli Skuter Yönetmeliği — Lexpera konsolide metin](https://www.lexpera.com.tr/mevzuat/yonetmelikler/elektrikli-skuter-yonetmeligi)
