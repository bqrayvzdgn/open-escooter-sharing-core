# 01 — Vizyon ve kapsam

**Aşama:** 1/5 (Vizyon → Gereksinimler → Alan modelleme → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Onaylandı (2026-12-14); inceleme bulgularıyla güncellendi (2026-12-15, [review-01-04.md](review-01-04.md))

> Bu doküman, tasarımın sıfırdan yeniden yapıldığı sürecin ilk adımıdır. Mevcut kod (`ARCHITECTURE.md` ve 19 birleşmiş PR) 1–4. aşamalarda **bilerek dikkate alınmaz**. 5. aşamada yeni tasarımla karşılaştırılır ve her parça için "kalır / değişir / silinir" kararı verilir.

---

## 1. Projenin amacı

Open E-Scooter Sharing Core bir ürün değildir. İki amacı vardır:

1. **Üzerine düşünülmüş bir açık kaynak çekirdek:** bir e-scooter paylaşım operatörünün kuruluşunda ihtiyaç duyduğu temel servisler, altyapı ve sistem tasarımı.
2. **Proje sahibinin gelişimi ve görünür kanıtı:** repoyu okuyan biri yalnızca kodu değil, kodun *neden böyle* olduğunu da görebilmeli: gereksinimler, alternatifler, kararlar.

Bu yüzden süreç de çıktının parçasıdır. Her tasarım aşaması `OESC/Tasarım/` altında bir doküman bırakır ve bir aşama bitmeden sonrakine geçilmez.

## 2. Kurgusal operatör: Kıyı Mobilite

Gerçek bir müşterimiz yok. Gereksinimlerin dayanacağı bir kaynak olsun diye gerçekçi ama kurgusal bir operatör tanımlıyoruz. "Bu neden core'da?" sorusunun cevabı her zaman bu operatörün ihtiyacına dayanır.

| Konu | Değer |
|---|---|
| Ad | Kıyı Mobilite (kurgusal; gerçek bir şirketle ilgisi yoktur) |
| Şehir | İstanbul, Anadolu yakası: Kadıköy ve Üsküdar |
| Filo | Açılışta **1.000** scooter, ilk yılın sonunda 3.000 |
| İş modeli | Kilit açma ücreti + dakika başı ücret; ileride paketler ve abonelik |
| Ekip | 2 backend geliştirici, 1 mobil geliştirici, 6–8 kişilik saha ekibi (batarya değişimi, toplama, basit bakım), 1–2 operasyon sorumlusu, 7/24 destek hattı (dış hizmet) |
| Donanım | Hazır IoT modüllü scooter'lar. Core açık bir cihaz protokolü yayınlar; protokolü farklı olan üretici için adaptör yazılır (04 ADR-017) |

**Filo büyüklüğü:** Yönetmelik operatörden en az 250 kendi skuterini istiyor (02 §1, madde 8(1)(ç)). 1.000 sayısı yasal bir şart değil; iki ilçe için gerçekçi bir açılış büyüklüğü olarak seçildi. İBB'nin 2021'de 1.000 araç istediğine dair haber doğrulanamadı (04 §11 risk listesi).

### Kıyı Mobilite'nin bir günü

Core'un neyi karşılaması gerektiğini görmek için:

- **Sürücü** uygulamayı açar, yakındaki scooter'ları görür, birini kiralar, kilit açılır, sürer, izinli bir yerde bitirir, ücreti kartından çekilir.
- **Saha ekibi** sabah düşük bataryalı araçların listesini alır, bataryaları değiştirir, arızalı aracı depoya götürür, yanlış yere park edilmiş araçları toplar.
- **Operasyon sorumlusu** filonun durumunu izler, bir bölgeyi geçici olarak kapatır (ör. bir etkinlik için), saha ekibine görev atar.
- **Destek** bir şikâyeti ya da kazayı kaydeder, yolculuğun geçmişine bakar, gerekirse iade yapar.
- **Belediye ve Bakanlık** yolculukların nerede başlayıp bittiğini, araçların nerede park ettiğini, hız sınırına uyulup uyulmadığını operatörün paylaştığı veriden görür.

## 3. Core nedir, ne değildir

**Ayırma ilkesi:** Core, *her* operatörün *ilk günden* ihtiyaç duyduğu şeydir. Bir operatörü rakiplerinden ayıran şey (fiyatlama stratejisi, talep tahmini, rota optimizasyonu, marka deneyimi) core değildir. Core bunların takılabileceği noktaları sağlar.

İkinci ilke: Core **arayüz değil, sistemdir.** Uygulamalar (sürücü, saha, operasyon paneli) core'un HTTP API'sini kullanır, core'un parçası değildir.

Üçüncü ilke — **mevzuat profili:** Alan modeli ülkeden bağımsızdır. Ülkeye özgü kurallar (yaş sınırı, U-Net, T.C. kimlik no, filo bandı) bir **mevzuat profili**nin içindedir: ayarlar + adaptörler. Core bugün yalnızca **Türkiye profili** ile gelir. Başka bir ülke, yeni bir profil yazarak core'u değiştirmeden kullanabilmelidir (02 NFR-MNT-02).

### Kapsam içi (yetenekler)

Burada yalnızca *ne* yapıldığı yazılır. *Nasıl* bölüneceği (modüller, servisler) 3. ve 4. aşamanın işidir.

| # | Yetenek | Kimin için | Gerekçe |
|---|---|---|---|
| Y1 | **Hesap ve oturum:** kayıt, giriş, roller (sürücü, saha, operasyon, destek), sözleşme onayı, yaş kuralı, iletişim bilgisi | Herkes | Yönetmelik yaş sınırı ve sözleşme istiyor. Oturum açma hazır bir kimlik sağlayıcıda; yaş doğrulama sağlayıcısı takılabilir |
| Y2 | **Araç ve filo:** araç kaydı, araç durumu (yaşam döngüsü), son konum ve batarya, yakındaki araçlar, araç tahsisi | Sürücü, saha, operasyon | Her şeyin merkezinde araç var |
| Y3 | **Cihaz iletişimi:** telemetri alma, cihaza komut (kilit aç/kilitle, hız sınırı, bip, bölge seti), bağlantı takibi | Sistem | Donanım olmadan kiralama olmaz; gerçek dünyanın zor problemleri burada |
| Y4 | **Bölgeler ve kurallar:** hizmet alanı, park/bitiş izni, yasak bölge, hız sınırlı bölge, geçici kapatma | Sürücü, operasyon, belediye | Aralık 2025 değişikliğiyle yasak bölgelerde otomatik hız kontrolü zorunlu |
| Y5 | **Kiralama:** başlat, sür, bitir; tek araç–tek sürücü garantisi; isteğe bağlı rezervasyon | Sürücü | Operatörün gelir kaynağı |
| Y6 | **Fiyatlama ve ödeme:** fiyat planı, ödeme yöntemi, ön provizyon, tahsilat, fatura, borç, iade; ödeme ve fatura sağlayıcısı takılabilir | Sürücü, operasyon, destek | Her operatör ücret alır; sağlayıcı değişir, akış değişmez |
| Y7 | **Saha operasyonu:** görev modeli (batarya değişimi, bakım, toplama, yerleştirme), görevin araç tahsisine bağlanması, otomatik görev üretimi ve yasal son tarihler | Saha, operasyon | Batarya değişimi olmadan filo bir günde durur |
| Y8 | **Resmî veri paylaşımı:** yolculuk, konum ve sözleşme verisinin İdare için gönderilmesi, aylık rapor | Belediye, Bakanlık | Yönetmelik veri paylaşımı istiyor |
| Y9 | **Bildirimler:** sürücüye, operasyona ve desteğe olay bildirimi; kanal sağlayıcısı takılabilir | Sürücü, operasyon, destek | Fatura, uyarı, görev ataması, kaza |
| Y10 | **Açık veri:** GBFS ile araç ve bölge bilgisinin yayınlanması | Üçüncü taraf uygulamalar, belediye | Sektör standardı; harita uygulamalarında görünmenin yolu |
| Y11 | **Vaka kaydı:** kaza, hasar ve şikâyet kaydı (vaka) | Destek, belediye | Yönetmelik aylık kaza ve şikâyet raporu istiyor (02 §1) |

### Kapsam dışı

| Konu | Neden dışarıda |
|---|---|
| Mobil uygulama, saha uygulaması, operasyon paneli | Core arayüz değil sistemdir; API ve OpenAPI sağlanır |
| Gerçek ödeme, e-fatura, SMS, push, yaş doğrulama sağlayıcıları | Sağlayıcıya özel; core yalnızca arayüz ve sahte (fake) uygulama sağlar |
| Rota optimizasyonu, talep tahmini, dinamik fiyatlama, otomatik yeniden dağıtım | Operatörü farklılaştıran özellikler; core bunlar için veri ve takılma noktası sağlar |
| Müşteri destek bilet sistemi, çağrı merkezi | Hazır araçlar kullanılır; core yalnızca raporlamaya yetecek vaka kaydını ve yolculuk/araç geçmişini sunar |
| Kampanya, promosyon, sadakat programı | Farklılaştırıcı; ileride takılabilir |
| Çok şehir / çok operatör (multi-tenant) | Kıyı Mobilite tek şehirde. Veri modeli genişlemeye engel olmaz ama bugün desteklenmez |
| Türkiye dışındaki mevzuat profilleri | Profil sınırı tasarlanır, yalnızca Türkiye profili yazılır |
| Scooter firmware'i | Üreticinin işi. Onun yerine bir **simülatör** cihaz davranışını taklit eder |

## 4. Mevzuat girdileri

Bu bölümün yerini [02 §1](02-requirements.md#1-mevzuat-doğrulanmış-girdiler) aldı. 02, yönetmelik metnini madde numaralarıyla işler. Bu aşamadaki ilk araştırmanın kaynakları aşağıda duruyor.

## 5. Başarı ölçütleri

Bu proje bir ürün olmadığı için başarı, satış ya da kullanıcı sayısıyla değil, şu sorularla ölçülür:

1. **İzlenebilirlik:** Core'daki her yetenek bu dokümandaki bir ihtiyaca, her mimari karar yazılı bir gerekçeye (ADR) bağlanıyor mu?
2. **Çalışır gösterim:** Kıyı Mobilite'nin bir günü (bölüm 2) simülatörle uçtan uca oynatılabiliyor mu? Simülatör hem cihazları hem de API üzerinden sürücü, saha, operasyon ve destek aktörlerini oynatır (04 §3).
3. **Zor problemler testle kanıtlı:** çift kiralama, kayıp/tekrar/sırasız cihaz mesajı, bağlantı kopması gibi durumlar otomatik testlerle gösteriliyor mu?
4. **Okunabilirlik:** Yeni bir geliştirici `OESC/Tasarım/`'ı okuyup bir yarım gün içinde sistemi anlatabiliyor mu?
5. **Yetkinlik:** Proje sahibinin hedeflediği alanlar (test, mesajlaşma, güvenlik, veritabanı/izleme, mimari, altyapı) kod + test + dokümanla gösteriliyor mu?

## 6. Tasarım ilkeleri

1. **Önce sorun, sonra çözüm.** Teknoloji seçimi gereksinimden çıkar. "Bunu öğrenmek istiyorum" tek başına gerekçe değildir. Bir seçim öğrenme hedefi için yapıldıysa ADR'de açıkça yazılır.
2. **Standartlara yaslan.** MDS, GBFS, OIDC, RFC 9457 gibi standartlar varken kendi biçimimizi icat etmeyiz.
3. **Takılabilirlik.** Dış sağlayıcılar (ödeme, e-fatura, bildirim, yaş doğrulama, U-Net) arayüz arkasındadır ve core sahte bir uygulamayla tek başına çalışır. Oturum açma bir standarda (OIDC) bağlıdır; sağlayıcı değiştirilebilir.
4. **Basit başla.** Bugün tek şehir, tek operatör. Ölçek ve dağıtım kararları sezgiye göre değil, **yazılı varsayımlara** (02 §4) göre verilir ve yük testiyle sınanır.
5. **Her karar yazılı.** Alternatif ve bedeliyle birlikte.

## Kaynaklar (ilk araştırma)

- [Elektrikli Skuter Yönetmeliği — Lexpera](https://www.lexpera.com.tr/mevzuat/yonetmelikler/elektrikli-skuter-yonetmeligi)
- [Resmî Gazete, 2 Aralık 2025](https://www.resmigazete.gov.tr/eskiler/2025/12/20251202-3.htm)
- [CNBC-e: Yüzde 30 yerlilik şartı, hız sınırı, veri paylaşımı](https://www.cnbce.com/haberler/elektrikli-scooterlara-yeni-duzenleme-yuzde-30-yerlilik-sarti-hiz-siniri-veri-paylasimi-h8683)
- [Milliyet: 15 yaş altı kullanamayacak](https://www.milliyet.com.tr/gundem/elektrikli-scooter-kullanimina-duzenleme-15-yas-alti-kullanamayacak-6522485)
- [Medyascope: İstanbul'da park edilemeyecek yerler](https://medyascope.tv/2021/08/26/istanbulda-e-scooterlarin-park-edemeyecegi-yerler-belirlendi-12-firma-izin-basvurusunda-bulundu/)
- [DonanımHaber: İBB düzenlemesi](https://www.donanimhaber.com/ibb-den-elektrikli-scooter-duzenlemesi-plaka-sistemine-gecilecek-ve-ucretler-duzenlenecek--123904)
