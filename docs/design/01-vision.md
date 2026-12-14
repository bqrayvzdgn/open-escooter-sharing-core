# 01 — Vizyon ve kapsam

**Aşama:** 1/5 (Vizyon → Gereksinimler → Alan modelleme → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Taslak, proje sahibinin onayını bekliyor
**Tarih:** 2026-12-14

> Bu doküman, tasarımın sıfırdan yeniden yapıldığı sürecin ilk adımıdır. Mevcut kod (`ARCHITECTURE.md` ve 19 birleşmiş PR) bu aşamada **bilerek dikkate alınmaz**; 5. aşamada yeni tasarımla karşılaştırılır ve her parça için "kalır / değişir / silinir" kararı verilir.

---

## 1. Projenin amacı

Open E-Scooter Sharing Core bir ürün değildir. İki amacı vardır:

1. **Üzerine düşünülmüş bir açık kaynak çekirdek:** bir e-scooter paylaşım operatörünün kuruluşunda ihtiyaç duyduğu temel servisler, altyapı ve sistem tasarımı.
2. **Proje sahibinin gelişimi ve görünür kanıtı:** repoyu okuyan biri yalnızca kodu değil, kodun *neden böyle* olduğunu da görebilmeli: gereksinimler, alternatifler, kararlar.

Bu yüzden süreç de çıktının parçasıdır. Her tasarım aşaması `docs/design/` altında bir doküman bırakır ve bir aşama bitmeden sonrakine geçilmez.

## 2. Kurgusal operatör: Kıyı Mobilite

Gerçek bir müşterimiz yok. Gereksinimlerin dayanacağı bir kaynak olsun diye gerçekçi ama kurgusal bir operatör tanımlıyoruz. "Bu neden core'da?" sorusunun cevabı her zaman bu operatörün ihtiyacına dayanır.

| Konu | Değer |
|---|---|
| Ad | Kıyı Mobilite (kurgusal; gerçek bir şirketle ilgisi yoktur) |
| Şehir | İstanbul, Anadolu yakası: Kadıköy ve Üsküdar |
| Filo | Açılışta **1.000** scooter, ilk yılın sonunda 3.000 *(bkz. not)* |
| İş modeli | Kilit açma ücreti + dakika başı ücret; ileride paketler ve abonelik |
| Ekip | 2 backend geliştirici, 1 mobil geliştirici, 6–8 kişilik saha ekibi (batarya değişimi, toplama, basit bakım), 1–2 operasyon sorumlusu |
| Donanım | Hazır IoT modüllü scooter'lar; cihaz MQTT ile konuşur, firmware operatörün değil üreticinin işidir |

> **Not (önerilen düzeltme):** Taslakta filo 300 olarak onaylanmıştı. İBB'nin 2021 yönergesiyle ilgili haberlere göre başvuru için **en az 1.000 scooter** şartı aranıyor ([haber](https://www.donanimhaber.com/ibb-den-elektrikli-scooter-duzenlemesi-plaka-sistemine-gecilecek-ve-ucretler-duzenlenecek--123904)). Bu şartın hâlâ yürürlükte olup olmadığı doğrulanmadı. Operatörün gerçekçi kalması için açılış filosu 1.000'e çekildi. İstenirse 300'e geri alınır ve operatör "pilot izinli" diye tanımlanır.

### Kıyı Mobilite'nin bir günü

Core'un neyi karşılaması gerektiğini görmek için:

- **Sürücü** uygulamayı açar, yakındaki scooter'ları görür, birini kiralar, kilit açılır, sürer, izinli bir yerde bitirir, ücreti kartından çekilir.
- **Saha ekibi** sabah düşük bataryalı araçların listesini alır, bataryaları değiştirir, arızalı aracı depoya götürür, yanlış yere park edilmiş araçları toplar.
- **Operasyon sorumlusu** filonun durumunu izler, bir bölgeyi geçici olarak kapatır (ör. bir etkinlik için), saha ekibine görev atar, şikâyet gelen bir yolculuğu inceler.
- **Belediye ve Bakanlık** yolculukların nerede başlayıp bittiğini, araçların nerede park ettiğini, hız sınırına uyulup uyulmadığını operatörün paylaştığı veriden görür.

## 3. Core nedir, ne değildir

**Ayırma ilkesi:** Core, *her* operatörün *ilk günden* ihtiyaç duyduğu şeydir. Bir operatörü rakiplerinden ayıran şey (fiyatlama stratejisi, talep tahmini, rota optimizasyonu, marka deneyimi) core değildir. Core bunların takılabileceği noktaları sağlar.

İkinci ilke: Core **arayüz değil, sistemdir.** Uygulamalar (sürücü, saha, operasyon paneli) core'un HTTP API'sini kullanır, core'un parçası değildir.

### Kapsam içi (yetenekler)

Burada yalnızca *ne* yapıldığı yazılır. *Nasıl* bölüneceği (modüller, servisler) 3. ve 4. aşamanın işidir.

| # | Yetenek | Kimin için | Gerekçe |
|---|---|---|---|
| Y1 | **Hesap ve kimlik:** kayıt, giriş, roller (sürücü, saha, operasyon), yaş doğrulama için takılma noktası | Herkes | Yönetmelik yaş sınırı koyuyor; doğrulama sağlayıcısı dışarıda, kuralın uygulanması core'da |
| Y2 | **Araç ve filo:** araç kaydı, araç durumu (yaşam döngüsü), son konum ve batarya, yakındaki araçlar | Sürücü, saha, operasyon | Her şeyin merkezinde araç var |
| Y3 | **Cihaz iletişimi:** telemetri alma, cihaza komut (kilit aç/kapat, hız sınırı, bip), bağlantı takibi | Sistem | Donanım olmadan kiralama olmaz; gerçek dünyanın zor problemleri burada |
| Y4 | **Bölgeler ve kurallar:** park/bitiş izni, yasak bölge, hız sınırlı bölge, geçici kapatma | Sürücü, operasyon, belediye | Aralık 2025 değişikliğiyle yasak bölgelerde **otomatik hız kontrolü zorunlu** |
| Y5 | **Kiralama:** başlat, sür, bitir; tek araç–tek sürücü garantisi; isteğe bağlı rezervasyon | Sürücü | Operatörün gelir kaynağı |
| Y6 | **Fiyatlama ve ödeme:** fiyat planı, ön provizyon, tahsilat, fatura, iade; ödeme sağlayıcısı takılabilir | Sürücü, operasyon | Her operatör ücret alır; sağlayıcı (iyzico, Stripe...) değişir, akış değişmez |
| Y7 | **Saha operasyonu:** görev modeli (batarya değişimi, bakım, toplama, yerleştirme), görevin araç durumuna bağlanması, otomatik görev üretimi (ör. batarya eşiği) | Saha, operasyon | Batarya değişimi olmadan filo bir günde durur |
| Y8 | **Resmî veri paylaşımı:** yolculuk ve araç verisinin belediye/Bakanlık için standart biçimde sunulması | Belediye, Bakanlık | Yönetmelik ve İBB yönergesi veri paylaşımı istiyor; MDS bunun için yazılmış standart |
| Y9 | **Bildirimler:** sürücüye ve operasyona olay bildirimi; kanal sağlayıcısı takılabilir | Sürücü, operasyon | Fatura, uyarı, görev ataması |
| Y10 | **Açık veri:** GBFS ile araç ve bölge bilgisinin yayınlanması | Üçüncü taraf uygulamalar, belediye | Sektör standardı; harita uygulamalarında görünmenin yolu |

### Kapsam dışı

| Konu | Neden dışarıda |
|---|---|
| Mobil uygulama, saha uygulaması, operasyon paneli | Core arayüz değil sistemdir; API ve OpenAPI sağlanır |
| Gerçek ödeme, SMS, push, kimlik doğrulama sağlayıcıları | Sağlayıcıya özel; core yalnızca arayüz ve sahte (fake) uygulama sağlar |
| Rota optimizasyonu, talep tahmini, dinamik fiyatlama, otomatik yeniden dağıtım | Operatörü farklılaştıran özellikler; core bunlar için veri ve takılma noktası sağlar |
| Müşteri destek bilet sistemi, çağrı merkezi | Hazır araçlar (Zendesk vb.) kullanılır; core yolculuk ve araç geçmişini sunar |
| Kampanya, promosyon, sadakat programı | Farklılaştırıcı; ileride takılabilir |
| Çok şehir / çok operatör (multi-tenant) | Kıyı Mobilite tek şehirde. Veri modeli genişlemeye engel olmaz ama bugün desteklenmez |
| Scooter firmware'i | Üreticinin işi. Onun yerine bir **simülatör** cihaz davranışını taklit eder |

## 4. Mevzuat girdileri

Domain kuralı uydurulmaz (CLAUDE.md). Aşağıdakiler araştırmadan gelir; **"doğrulanacak"** işaretliler resmî metinden kontrol edilmeden kural olarak koda geçmez. Sayısal değerler her zaman ayardan gelir, koda gömülmez.

| Konu | Bulgu | Core'a etkisi | Durum |
|---|---|---|---|
| Azami hız | Elektrikli skuter en fazla 25 km/sa | Varsayılan hız sınırı ayarı | Yönetmelik tanımı ([Lexpera](https://www.lexpera.com.tr/mevzuat/yonetmelikler/elektrikli-skuter-yonetmeligi)) |
| Yasak bölgede hız | Aralık 2025 değişikliği: paylaşımlı işletmelere yasaklı bölgelerde **otomatik hız kontrolü** yükümlülüğü | Y3 + Y4: bölge kuralı → cihaza hız komutu zorunlu yetenek | Doğrulanacak ([Resmî Gazete 2.12.2025](https://www.resmigazete.gov.tr/eskiler/2025/12/20251202-3.htm), [CNBC-e](https://www.cnbce.com/haberler/elektrikli-scooterlara-yeni-duzenleme-yuzde-30-yerlilik-sarti-hiz-siniri-veri-paylasimi-h8683)) |
| Yaş sınırı | Kaynaklar çelişiyor: 15 (İBB 2021), 16, 18 (taslak) | Y1: yaş kuralı ayarlanabilir, doğrulama takılabilir | Doğrulanacak ([Milliyet](https://www.milliyet.com.tr/gundem/elektrikli-scooter-kullanimina-duzenleme-15-yas-alti-kullanamayacak-6522485), [e-yaşam rehberi](https://www.e-yasamrehberi.com/oto-rehberi/elektrikli-skuter-kurallari-ve-cezalari.html)) |
| Park | Yalnızca belediyenin izin verdiği yerlerde; park yasağı olan yerler haritada gösterilir | Y4: bitiş izni bölge kuralıdır | İBB yönergesi ([Medyascope](https://medyascope.tv/2021/08/26/istanbulda-e-scooterlarin-park-edemeyecegi-yerler-belirlendi-12-firma-izin-basvurusunda-bulundu/)) |
| Veri paylaşımı | Kiralama ve bırakma yeri, kullanım alanı Bakanlık ve İBB tarafından görülebilmeli | Y8 | Doğrulanacak: hangi biçim, hangi sıklık |
| İzin | Bakanlıktan yetki belgesi + yerel izin, 2 yıl | Core'u doğrudan etkilemez | Bilgi |
| Tek kişilik kullanım, çağrı merkezi, %30 yerlilik | Haberlerde geçiyor | Core'u etkilemez (donanım ve işletme konusu) | Bilgi |

## 5. Başarı ölçütleri

Bu proje bir ürün olmadığı için başarı, satış ya da kullanıcı sayısıyla değil, şu sorularla ölçülür:

1. **İzlenebilirlik:** Core'daki her yetenek bu dokümandaki bir ihtiyaca, her mimari karar yazılı bir gerekçeye (ADR) bağlanıyor mu?
2. **Çalışır gösterim:** Kıyı Mobilite'nin bir günü (bölüm 2) simülatörle uçtan uca oynatılabiliyor mu?
3. **Zor problemler testle kanıtlı:** çift kiralama, kayıp/tekrar/sırasız cihaz mesajı, bağlantı kopması gibi durumlar otomatik testlerle gösteriliyor mu?
4. **Okunabilirlik:** Yeni bir geliştirici `docs/design/`'ı okuyup bir yarım gün içinde sistemi anlatabiliyor mu?
5. **Yetkinlik:** Proje sahibinin hedeflediği alanlar (test, mesajlaşma, güvenlik, veritabanı/izleme, mimari, altyapı) kod + test + dokümanla gösteriliyor mu?

## 6. Tasarım ilkeleri

1. **Önce sorun, sonra çözüm.** Teknoloji seçimi gereksinimden çıkar; "bunu öğrenmek istiyorum" tek başına gerekçe değildir, ama bir gereksinim zaten o teknolojiyi istiyorsa öğrenme hedefiyle örtüşmesi artıdır.
2. **Standartlara yaslan.** MDS, GBFS, RFC 9457 gibi standartlar varken kendi biçimimizi icat etmeyiz.
3. **Takılabilirlik.** Dış sağlayıcılar (ödeme, bildirim, kimlik doğrulama) arayüz arkasındadır; core sahte uygulamayla tek başına çalışır.
4. **Basit başla.** Bugün tek şehir, tek operatör. Ölçek ve dağıtım kararları 2. aşamadaki gerçek sayılara göre verilir, tahmine göre değil.
5. **Her karar yazılı.** Alternatif ve bedeliyle birlikte.

## 7. Açık sorular (sonraki aşamalara)

| Soru | Hangi aşamada |
|---|---|
| Yaş sınırının ve yasak bölge hız kuralının resmî metni | 2 — Gereksinimler (mevzuat doğrulaması) |
| Resmî veri paylaşımının biçimi: MDS mi, Bakanlığın kendi biçimi mi? | 2 |
| Kapasite: günlük yolculuk, eşzamanlı yolculuk, cihaz mesaj hızı | 2 |
| Saha görevleri hangi olaylardan otomatik üretilir? | 3 — Alan modelleme |
| Yeteneklerin modüllere / servislere bölünmesi | 3 ve 4 |

## Kaynaklar

- [Elektrikli Skuter Yönetmeliği — Lexpera](https://www.lexpera.com.tr/mevzuat/yonetmelikler/elektrikli-skuter-yonetmeligi)
- [Resmî Gazete, 2 Aralık 2025](https://www.resmigazete.gov.tr/eskiler/2025/12/20251202-3.htm)
- [CNBC-e: Yüzde 30 yerlilik şartı, hız sınırı, veri paylaşımı](https://www.cnbce.com/haberler/elektrikli-scooterlara-yeni-duzenleme-yuzde-30-yerlilik-sarti-hiz-siniri-veri-paylasimi-h8683)
- [Milliyet: 15 yaş altı kullanamayacak](https://www.milliyet.com.tr/gundem/elektrikli-scooter-kullanimina-duzenleme-15-yas-alti-kullanamayacak-6522485)
- [Medyascope: İstanbul'da park edilemeyecek yerler](https://medyascope.tv/2021/08/26/istanbulda-e-scooterlarin-park-edemeyecegi-yerler-belirlendi-12-firma-izin-basvurusunda-bulundu/)
- [DonanımHaber: İBB düzenlemesi](https://www.donanimhaber.com/ibb-den-elektrikli-scooter-duzenlemesi-plaka-sistemine-gecilecek-ve-ucretler-duzenlenecek--123904)
