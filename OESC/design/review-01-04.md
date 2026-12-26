# İnceleme — 01–04 tasarım dokümanları

**Tarih:** 2026-12-14
**İncelenen sürüm:** `ea97c04` — [01-vision.md](01-vision.md), [02-requirements.md](02-requirements.md), [03-domain.md](03-domain.md), [04-system-design.md](04-system-design.md)
**Durum:** Kararlar verildi (2026-12-15); kabul edilenler 01–04'e işlendi
**Sonradan değişen:** ADR-008 2026-12-26'da değişti, Redis kalıyor. Aşağıdaki Redis ifadeleri inceleme tarihindeki karara göredir.
**Sonraki adım:** Kabul edilen bulgular 01–04'e işlenir, ardından 5. aşamaya (mevcut kodla karşılaştırma) geçilir.

Bu doküman dört tasarım dokümanının birbirine, yönetmelik tablosuna ve seçilen teknolojilerin gerçek davranışına karşı kontrolünün sonucudur. Satır numaraları `ea97c04` commit'ine göredir.

## Nasıl kullanılır

Her bulgunun bir kimliği var. Harf grubu gösterir; grup içindeki sıra önem sırasıdır.

| Harf | Grup | Ne zaman ele alınmalı |
|---|---|---|
| **O** | Olumlu: korunacaklar | — |
| **K** | Kritik: bir değişmezi ya da güvenliği kırar | Kod yazılmadan önce |
| **M** | Mimari kararlarda açık kalanlar | 5. aşamadan önce |
| **U** | Dokümanlar arası uyuşmazlıklar | 5. aşamadan önce |
| **E** | Eksik gereksinimler | Yeni yol haritasından önce |
| **R** | Mevzuat, standart ve lisans riskleri | Yeni yol haritasından önce |
| **T** | Teknik tuzaklar (MQTT, PostgreSQL, PostGIS) | İlgili adım kodlanmadan önce |
| **G** | İleride çıkacak kurallar | İlgili adım kodlanmadan önce |
| **S** | Süreç ve doküman düzeni | 5. aşamada |
| **N** | Küçük düzeltmeler | Fırsat buldukça |

- Her bulgunun sonundaki **Karar** satırına `kabul`, `ret` ya da kısa bir not yaz. Genel notlar için en alttaki "Proje sahibinin notları" bölümü var.
- Sonraki oturumda bu dosya ve notlar birlikte verilir; kabul edilenler 01–04'e işlenir.
- "Doğrulanmalı" diye işaretli iddialar hukukçu ya da üretici görüşü ister; kural olarak koda geçmez.

## Özet

- **5 olumlu, 45 olumsuz** bulgu.
- Kod yazılmadan önce çözülmesi gereken beş kritik bulgu:
  - **K1:** Lease onayı kaybolabilir; aynı araç iki kez kiralanır.
  - **K2:** Telemetri birincil anahtarı, PostgreSQL'in partition kuralı yüzünden bu hâliyle kurulamaz.
  - **K3:** Görev bitince arızalı araç kısa bir süre kiralanabilir görünür.
  - **K4:** Bitiş izni eski konumla soruluyor; çevrimdışı araçta sürücü yolculuğu bitiremeyebilir.
  - **K5:** Çevrimdışı biten araç fiziksel olarak açık kalıyor.
- En çok dokunulacak doküman 04 (özellikle §5, §6, ADR-006, ADR-007, ADR-009); ardından 03 §3.1 ve §6.

---

## O — Olumlu: korunacaklar

**O1 · İzlenebilirlik zinciri.** Yetenekler (Y1–Y11) → FR/NFR kimlikleri → context'ler (03 §8) → ADR'ler → kalite senaryoları (04 §8). 02'nin girişindeki "bağlanamayan bir şey core'a girmez" kuralı, repoyu okuyana her parçanın neden var olduğunu gösteriyor.

**O2 · Mevzuat disiplini.** 02 §1 yönetmeliği madde madde işliyor; kaynağın sınırı dürüstçe yazılmış (konsolide metin açılamadı, 21. maddeden sonrası özetten). Doğrulanamayan konuya kural yazılmıyor, bütün eşikler ayardan geliyor. 01'deki çelişkili yaş bilgisi yönetmelik metniyle çözülmüş.

**O3 · Sıcak noktaların çözümü.** "Tahsis" kavramı FR-RT-02 ile FR-OP-03'ü tek bir değişmezde topluyor (03 §3.1). Araç durumu, her birinin tek sahibi olan bileşenlerden türetiliyor. MDS iç model değil, dışarıya konuşulan dil. Görevin aracı oluşturulunca değil üstlenilince tahsis etmesi (03 §3.2) gereksiz kilidi önlüyor.

**O4 · Ölçeğe dürüst bakış.** Kapasite hesabı (02 §4) mikroservisi, Kafka'yı ve Redis'i gerekçesiyle eliyor. ADR-008 "önce ölç, sonra ekle" diyor; ADR-011 "Gerekçe (dürüst)" başlığıyla Kubernetes'in yetkinlik için seçildiğini açıkça yazıyor. Her ADR'de "Elenen" ve "Bedel" var.

**O5 · Gerçek arıza durumlarına odak.** Bitiş anı, sürücünün düğmeye bastığı an. Komutun teslim süresi ile kiralamanın bekleme süresi ayrılmış (04 §6.2); bu, 4.4'te bulunan hatayı tasarım düzeyinde çözüyor. ADR-007 hibrit bölge kararını ~50 m'lik bir hesapla gerekçelendiriyor. Çevrimdışı bitişte konumun yaşı saklanıyor (03 §3.3). 04 §8 her senaryoyu bir mekanizmaya bağlıyor.

---

## K — Kritik: bir değişmezi ya da güvenliği kırar

### K1 — Lease onayı kaybolabilir; aynı araç iki kez kiralanır

- **Yer:** 04 §6.1 (satır 184), ADR-006 (satır 259–263)
- **Sorun:** Lease yalnızca "tahsis yazıldı, kiralama yazılmadı" çöküşünü karşılıyor. Kiralama yazıldıktan sonra, tahsis onaylanmadan süreç çökerse lease 30 sn sonra düşer ama kiralama yaşamaya devam eder: outbox'tan provizyon ve kilit açma ilerler. Bu arada araç ikinci bir sürücüye tahsis edilebilir. Onay adımı sıra diyagramında da yok. Onay olayla taşınırsa RabbitMQ'nun 5 dakikalık kesintisi (04 §8) aynı sonucu doğurur.
- **Ek durum:** Aynı `Idempotency-Key` ile gelen tekrar istek, ilk istek tahsis ile kayıt arasındayken gelirse kendi kiralaması için `409` alır.
- **Etki:** FR-RT-02, NFR-CON-01.
- **Öneri (seçenekler):**
  1. Tahsis ve kiralama kaydı aynı PostgreSQL transaction'ında yazılsın. ADR-003 zaten tek veritabanı diyor; lease'e gerek kalmaz. Bedeli: Filo'nun tahsis API'si dışarıdan gelen transaction'ı kullanır, iki modül aynı veritabanına bağlı kalır.
  2. Lease korunsun ama onay güvenilir hâle getirilsin (süreç içi outbox işleyicisi); lease düşmeden önce Kiralama'ya "bu tahsise bağlı kiralama var mı?" diye sorulsun.
  3. Her iki durumda tahsis istek kimliğine bağlansın; tekrar eden istek kendi tahsisini tanısın.
- **Karar:** **kabul** — Seçenek 1: tahsis, kiralama ve outbox aynı transaction'da; lease kalktı. 04 §6.1, ADR-006.

### K2 — Telemetri birincil anahtarı bu hâliyle kurulamaz

- **Yer:** 04 §5 (satır 142), ADR-003
- **Sorun:** PostgreSQL'de partition'lı bir tablonun birincil anahtarı, partition anahtarının bütün sütunlarını içermek zorunda. `(device_id, epoch, seq)` tek başına PK olamaz. Partition alım zamanına göre seçilirse alım zamanı PK'ya girer; gece yarısını geçen bir tekrar başka partition'a düşer ve yakalanmaz.
- **Etki:** NFR-CON-02 ve onu kanıtlayacak "zor problem" testi yanlış bir temele oturur.
- **Mevcut kodda:** Sorun zaten çözülmüş (`src/Services/EScooterSharing.Telemetry/Infrastructure/Migrations/20261206164243_TelemetryIngestion.cs`, satır 77–80): `PRIMARY KEY (vehicle_id, epoch, seq, device_ts)`, `PARTITION BY RANGE (device_ts)` ve bir DEFAULT partition. Tekrar eden mesaj aynı `device_ts`'i taşıdığı için aynı partition'a düşer ve PK onu yakalar.
- **Öneri:** 04 §5 ve ADR-003 bu çözümle güncellensin. Anahtar 04'teki gibi `device_id` kalsın: mevcut koddaki `vehicle_id` ile cihaz değiştiğinde eski ve yeni cihazın sıra numaraları aynı anahtar altında karışır (5. aşama notu). Saati bozuk cihazın satırları DEFAULT partition'a düşer; bu partition'ın saklama ve temizlik kuralı ayrıca yazılsın.
- **Karar:** **kabul** — `PARTITION BY RANGE (device_ts)`, PK `(device_id, epoch, seq, device_ts)`, DEFAULT partition alım zamanıyla temizlenir. 04 §5, ADR-003, ADR-012.

### K3 — Görev bitince arızalı araç kısa bir süre kiralanabilir görünür

- **Yer:** 04 §6.4 adım 3 (satır 206), 03 §6 (satır 263)
- **Sorun:** Görev tamamlanınca tahsis senkron olarak bırakılıyor; hizmet durumu ise "Görev tamamlandı" olayıyla, sonradan değişiyor. Arada bakıma gitmesi gereken araç "hizmette + tahsis yok" durumundadır, yani kiralanabilir görünür.
- **Etki:** 03 §3.1'de C yolu tam olarak "bakımdaki arızalı araç kiralanabilir hâle gelir" diye elenmişti (satır 128). FR-OP-03.
- **Öneri:** Filo'ya tek bir komut: "tahsisi bırak ve hizmet durumunu X yap". İkisi aynı transaction'da değişsin. 03 §1.7'deki "Araç serbest bırakıldı (ya da Araç bakıma alındı)" ifadesi zaten bu tek adımı anlatıyor.
- **Karar:** **kabul** — "Tahsisi bırak + hizmet durumunu X yap" tek Filo komutu, görev kaydıyla aynı transaction'da. 03 §3.1, 04 §6.4.

### K4 — Bitiş izni eski konumla soruluyor

- **Yer:** 04 §6.2 adım 1 (satır 188), FR-RT-05, FR-ZN-05, FR-ZN-06, 03 §3.3
- **Sorun:** Cihaz bitişten önce çevrimdışı olduysa (bodrum, tünel, kapalı otopark) Filo'daki son konum eskidir. İzin çıkmazsa sürücü yolculuğu bitiremez ve ödemeye devam eder; bu, NFR-AVL-01'in gerekçesinin ("bitiremeyen sürücü para ödemeye devam eder") tam tersi. 03 §3.3 yalnızca bitişten sonrasını (hangi görevin açılacağını) çözüyor; iznin nasıl verileceğini söylemiyor. Çevrimiçi araçta da 5 sn'lik telemetri aralığı ve filtre yüzünden, ADR-007'deki ~50 m gecikme bitiş kontrolünde de var.
- **Etki:** FR-RT-05 ile FR-ZN-05 çatışır. 04 §8'deki "cihaz bodrumda" senaryosu bitiş iznini atlıyor.
- **Öneri:** Konum yaşı için bir kural yazılsın: eşiği aşan konumda bitişe izin verilsin, kayıt "konum doğrulanamadı" diye işaretlensin, "aracı bul" görevi açılsın. Seçenekler: bitiş isteğinde telefon konumunu ikinci kaynak olarak almak; bitişte cihazdan anlık konum istemek.
- **Karar:** **kabul** — Konum eşikten eskiyse anlık konum istenir; gelmezse bitiş kabul + "konum doğrulanamadı" + kontrol görevi. Telefon konumu yalnızca kanıt. FR-RT-09, 03 §3.5, ADR-016.

### K5 — Çevrimdışı biten araç fiziksel olarak açık kalıyor

- **Yer:** 04 §6.2 adım 3–5 (satır 190–192), 04 §8 (satır 312)
- **Sorun:**
  - Sürücü bitirdikten sonra araca binmeye devam edebilir; yolculuk ücretsiz uzar.
  - Kilit komutu hareket eden araca ulaşırsa ya sürüş sırasında kilitler (güvenlik sorunu) ya da reddedilir ve araç kiralamasız, açık kalır.
  - Komutun 24 saatlik süresi dolar ve araç sonra bağlanırsa "kilit bekliyor" işareti hiç kalkmaz.
- **Öneri:** "Bitişten sonra hareket" olayı tanımlansın (operasyon uyarısı + olay kaydı). Kilit reddedilirse araç durunca yeniden denensin. "Kilit bekliyor" işareti komut onayına değil, telemetrideki kilit durumuna bağlansın.
- **Karar:** **kabul** — "Kilit bekliyor" telemetrideki kilit durumuna bağlandı; hareket hâlinde kilit reddi ve yeniden deneme; bitişten sonra hareket olayı. FR-DV-07, FR-RT-10, 03 §3.6.

---

## M — Mimari kararlarda açık kalanlar

### M1 — Cihaz protokolünün sahibi belirsiz

- **Yer:** 01 §2 (satır 31), 03 §5 (satır 205), ADR-007, ADR-010, NFR-CON-02, FR-DV-03, FR-DV-04
- **Sorun:** 01 "firmware üreticinin işi", 03 "ACL: MQTT protokolü" (yani dış model) diyor. Ama tasarım cihazdan şunları bekliyor: `sync_zones` ve set sürümü (ADR-007), `(epoch, seq)` (NFR-CON-02), komut tekilleştirme (FR-DV-03), çevrimdışı tampon (FR-DV-04), MQTT 5 user property (ADR-010). Hazır IoT modülleri çoğu zaman kendi protokolüyle, bazen yalnızca MQTT 3.1.1 ile gelir (**doğrulanmalı**: hedef üreticilere göre).
- **Öneri:** Yeni ADR: "Core açık bir cihaz protokolü yayınlar; farklı protokollü üretici için cihaz geçidinde adaptör (ACL) yazılır." Özellikler zorunlu ve opsiyonel diye ayrılsın. MQTT 3.1.1 cihazda iz bağlamı komut kimliğiyle eşlensin.
- **Karar:** **kabul** — ADR-017: core açık cihaz protokolü (zorunlu/opsiyonel), farklı üretici için geçitte adaptör. Üretici desteği risk R-05.

### M2 — NFR-PERF-01 kiralama akışıyla tutmuyor

- **Yer:** 02 NFR-PERF-01 (satır 189), 04 §6.1 (satır 153–182)
- **Sorun:** Kilit açma yolunda sırayla: dış sağlayıcıdan ön provizyon, dört outbox → RabbitMQ atlaması (Kiralama→Ödeme, Ödeme→Kiralama, Kiralama→Geçit, Geçit→Kiralama) ve iki MQTT atlaması. "Toplam p95 < 3 sn, sistem payı < 500 ms" bütçesinde ödeme sağlayıcısının gecikmesi yok. Her outbox atlaması, aktarıcının tarama aralığı kadar gecikme ekler.
- **Öneri:** Bütçe parçalansın: sistem, ödeme sağlayıcısı, cihaz. Outbox aktarıcısının gecikmesi bir tasarım parametresi olsun ve yük testinde ölçülsün. Gerekirse provizyonu kilit açma yolundan çıkaran bir model bir ADR'de tartılsın.
- **Karar:** **kabul** — NFR-PERF-01 bütçesi sistem / ödeme / cihaz diye bölündü; outbox aktarıcısı sinyalle uyanır, gecikmesi ölçülür. Provizyonu yoldan çıkarmak ölçüm sonrasına bırakıldı.

### M3 — Yük ayrımı gerekçesi yarıda kalıyor

- **Yer:** ADR-001 (satır 222), ADR-003 (satır 232–239), 04 §5 (satır 140), 03 §3.4
- **Sorun:** Cihaz geçidi "yük artışı API'yi etkilemesin" diye, telemetri veritabanı "yazma yükü farklı" diye ayrıldı. Ama:
  - Konum akışı yine Core API'ye giriyor: Filo konumu, Bölgeler değerlendirmesi, U-Net.
  - U-Net kuyruğu Core DB'de. 02 §4'e göre 1. yıl sonunda günde ~2 milyon, tasarım payında ~20 milyon satır (bu tahmin de belirsiz, bkz. N3).
  - Her konum olayı ayrıca bir outbox ve bir inbox satırı yazıyor.
- **Öneri:** `(epoch, seq)` taşıyan konum olayları "sürümlü durum aktarımı" sayılsın: inbox yerine sürüm karşılaştırması yeter, bir olayın kaybını bir sonraki telafi eder. U-Net'in yeri (Core mu, geçit mi) ve Core DB'nin yazma yükü ADR-003'e yazılsın.
- **Karar:** **kabul** — Konum olayları sürümlü durum aktarımı (outbox/inbox yok, ADR-015); U-Net Core'da (ADR-019); Core DB yazma yükü 04 §5'te.

### M4 — %99,9 hedefi tasarımda karşılanmıyor

- **Yer:** NFR-AVL-01 (satır 192), NFR-AVL-02, ADR-004 (satır 248), ADR-011 (satır 292)
- **Sorun:** Mosquitto, PostgreSQL ve RabbitMQ tek kopya. Replika sayısı ve yedekleme / PITR (RPO, RTO) kararı yok; oysa NFR-AVL-02 "veri kaybı yok" diyor. Kilit açma yolunda dış ödeme sağlayıcısı var. ADR-011'in bağlamında NFR-AVL-01 anılıyor ama karar yalnızca yerel bir kind kümesi.
- **Ek:** Core API birden fazla replikayla çalışırsa zamanlanmış işler (lease temizleyici, 60 sn bekleme, görev son tarihi, U-Net göndericisi) tek örnekte çalışmalı (`SKIP LOCKED` ya da lider seçimi).
- **Öneri:** Hedef daraltılsın (ör. "core bileşenleri için tasarım hedefi; dış sağlayıcılar hariç; ölçülmez") ya da HA ve yedekleme için bir ADR yazılsın.
- **Karar:** **kabul (daraltma)** — %99,9 core için tasarım hedefi, ölçülmez; HA ve yedekleme ADR-013'te; zamanlanmış işler çok kopyada güvenli. NFR-AVL-03 eklendi.

### M5 — ADR-009'un (Keycloak) yan etkileri yazılmamış

- **Yer:** ADR-009 (satır 279–283), 03 §1.1, 01 §3 (satır 72), 01 §6 ilke 3 (satır 107), ARCHITECTURE.md yetkinlik tablosu (satır 52)
- **Sorun:**
  - ARCHITECTURE.md'deki "Güvenlik" yetkinlik satırının başlığı "JWT ve refresh token". Keycloak'a geçince bu kanıt gider. ADR-011 yetkinliği gerekçe sayarken ADR-009 bu etkiyi hiç anmıyor.
  - Kayıt Keycloak'ta olunca 03 §1.1'deki "Sürücü kaydoldu" olayını kim üretiyor? İlk API çağrısında hesap açma mı, Keycloak'ın olay dinleyicisi mi?
  - Kişisel veri iki yerde duruyor (Keycloak ve `accounts`); KVKK silmesi de iki yerde yapılmalı.
  - 01 "kimlik doğrulama sağlayıcısı arayüz arkasında, sahte uygulamayla çalışır" diyor; Keycloak'ın sahtesi yok. OIDC standardı sayesinde başka bir sağlayıcıyla değiştirilebilir, ama bu yazılmamış. 01'deki "kimlik doğrulama" ifadesinin oturum açmayı mı, yaş/kimlik doğrulamayı mı kastettiği de belirsiz.
- **Öneri:** ADR-009'a "Yetkinlik etkisi" ve "Hesap açma akışı" bölümleri eklensin. "Güvenlik" satırı için yeni kanıt planı: OIDC/PKCE entegrasyonu, yetki politikaları, cihaz mTLS'i, T.C. no şifreleme, rate limiting.
- **Karar:** **kabul** — ADR-009'a hesap açma akışı, değiştirilebilirlik, KVKK ve yetkinlik etkisi eklendi. Keycloak kararı korundu; proje sahibinin son onayına bırakıldı.

---

## U — Dokümanlar arası uyuşmazlıklar

### U1 — 03 §6'da 04'ün kullandığı olaylar yok

- **Yer:** 03 §6 (satır 243–265), 04 §6
- **Eksik olaylar:**
  - Kiralama → Ödeme: "Kiralama istendi". 04 §6.1'de provizyonu bu olay tetikliyor.
  - Filo → Cihaz iletişimi: "Araç kaydedildi / cihaz bağlandı / cihaz değişti". Cihaz–araç eşlemesi ve cihaz kimlik bilgisi buna bağlı; 03 §1.2'deki "Cihaz kimlik bilgisi üretildi" olayının da sahibi yok.
  - Ödeme → Kimlik: "Ödeme yöntemi eklendi / silindi". Kiralamaya uygunluk kuralı (03 §1.1) bunu istiyor.
  - Bölgeler → Cihaz iletişimi: "Bölge seti yayınlandı". ADR-007'deki `sync_zones` için gerekli.
  - Olay kaydı → Saha: kaza → muayene, şikâyet → toplama. 03 §1.7 bunu varsayıyor; ama §6'da olay kaydının olaylarını yalnızca Veri paylaşımı dinliyor. Telefonla bildirilen bir kaza muayene görevi doğurmuyor.
- **Ek:** "Uygunsuz park bildirildi" olayının (03 §1.7) kaynağı hiçbir context'te yok. 03 §6'daki "Sürücü kiralamaya uygun oldu" olayı, 04 §6.1'deki senkron okuma varken gereksiz; biri seçilmeli.
- **Karar:** **kabul** — 03 §6 olay tablosu tamamlandı: kiralama istendi, cihaz eşleme, ödeme yöntemi, bölge seti, vaka → saha. Uygunluk olayı kaldırıldı (senkron okuma).

### U2 — "Kilit bekliyor" 03'te yok

- **Yer:** 04 §6.2 adım 5 (satır 192), 03 §3.1 (satır 134–141), ADR-006 (satır 261)
- **Sorun:** 04 yeni bir durum bileşeni ekliyor; 03'teki bileşen tablosunda ve "kiralanabilir mi?" formülünde yok. Filo'ya nasıl yazıldığı belirsiz. Senkronsa ADR-006'nın "tek istisna" iddiası bozulur; olaysa Filo, 03 §6'da Kiralama'nın olaylarını dinlemiyor. Kilit onayı da 03 §6'ya göre yalnızca komutu isteyen Kiralama'ya gidiyor.
- **Öneri:** Bileşen 03 §3.1'e eklensin; sahibi ve onu besleyen olay yazılsın (bkz. K5).
- **Karar:** **kabul** — Kilit bekliyor ayrı alan değil, türetme (tahsis yok + kilitsiz). 03 §3.1.

### U3 — Kimlik context'i 04'te değişti, 03 güncellenmedi

- **Yer:** 03 §4 (satır 160), 03 §5, 04 §5 (satır 133), ADR-009
- **Sorun:** 03'te adı "Kimlik (Identity)", türü "Genel"; roller de burada. 04'te "Hesap" modülü ve `accounts` şeması var; sözleşme, yaş ve uygunluk "alana özgü" sayılıyor (yani Genel değil); roller Keycloak'ta.
- **Öneri:** 03'te iki parçaya bölünsün: Kimlik doğrulama (Genel, Keycloak) ve Hesap (Destekleyici, core modülü).
- **Karar:** **kabul** — 03'te Kimlik doğrulama (Genel) ve Hesap (Destekleyici) diye bölündü.

### U4 — MDS 04'te hiç geçmiyor

- **Yer:** 03 §4 (satır 168), 03 §3.1 (satır 143), FR-FL-02, 04 (hiçbir yerde)
- **Sorun:**
  - 03, Veri paylaşımına "MDS ve GBFS yayını" görevini veriyor; 04'te MDS uç noktası da tüketicisi de yok.
  - 03 §3.1'deki bileşenlerle MDS'nin `on_trip` ve `reserved` durumları ayırt edilemiyor; ikisi de "tahsis: kiralama". Yolculuğun fazı gerekiyor.
  - FR-FL-02 durumun "geçmişiyle" tutulmasını istiyor; 04 §5'te durum geçmişi tablosu yok.
- **Öneri:** MDS'nin rolü kararlaştırılsın: yalnızca U-Net için referans mı, ayrı bir yayın mı? Türetilmiş durumun kim tarafından ve hangi olaylarla hesaplandığı yazılsın.
- **Karar:** **kabul** — MDS yalnızca dış dil ve U-Net için referans; ayrı MDS yayını yok. Tahsis fazı eklendi; Filo durum geçmişi tutar.

### U5 — Tasarım ilkesi 4 ile 02 §4 çelişiyor

- **Yer:** 01 §6 ilke 4 (satır 108), 02 §4 (satır 167–169)
- **Sorun:** İlke "ölçek kararları 2. aşamadaki gerçek sayılara göre verilir, tahmine göre değil" diyor. 02 §4'ün başlığı "Kapasite tahmini", metni "ölçüm değildir" diyor.
- **Öneri:** İlke "yazılı varsayımlara göre, sezgiye göre değil" diye düzeltilsin.
- **Karar:** **kabul** — 01 §6 ilke 4 "yazılı varsayımlara göre" oldu.

---

## E — Eksik gereksinimler

### E1 — Ödeme yöntemi ve provizyonun aşılması

- **Yer:** 02 §3.6, 03 §1.1 (satır 25–28), 03 §7 (satır 279)
- **Sorun:** Kart ekleme/silme için FR yok; 03 §1.1 bu adımı kullanıyor ve FR-PY-02'ye atıf yapıyor, ama FR-PY-02 provizyonla ilgili. Kart verisinin core'a hiç girmemesi (sağlayıcı token'ı, PCI kapsamı) yazılmamış. Uzun bir yolculuğun ücreti provizyonu aşarsa ne olacağı belirsiz; 03 §7'deki "provizyon ≥ tahsilat" değişmezi bunu yasaklıyor ama çözüm vermiyor (ek provizyon, fark tahsilatı ya da borç).
- **Karar:** **kabul** — FR-PY-08 (ödeme yöntemi, token), FR-PY-09 (ek provizyon, fark borç). Değişmez 03 §7'de güncellendi.

### E2 — Fatura, vergi ve fiyat sürümü

- **Yer:** FR-PY-01, FR-PY-03, 03 §5, 04 §2
- **Sorun:**
  - Türkiye'de bireysel müşteriye elektronik fatura genelde GİB'e bağlı bir e-Arşiv entegratörü üzerinden kesilir ve KDV satırı ister (**doğrulanmalı**). Entegratör dış sistem listesinde yok; fiyat planında (kilit açma + dakika + para birimi) vergi yok.
  - "Sürücü başlattığı andaki fiyatı öder" kuralı, fiyat planlarının yürürlük tarihiyle sürümlenmesini gerektirir; olay geç gelse bile doğru plan seçilmeli.
  - Dakika yuvarlama kuralı (başlayan dakika mı, saniye mi) yok.
- **Karar:** **kabul** — FR-PY-01 (vergi, yuvarlama), FR-PY-10 (fiyat sürümü), FR-PY-11 (e-fatura adaptörü). e-Arşiv ayrıntısı risk R-04.

### E3 — U-Net'e "sözleşme verisi" de gidiyor

- **Yer:** 02 §1 16(2) (satır 39), FR-RP-01 (satır 144), 03 §3.4
- **Sorun:** Madde "seri no ya da plaka, konum **ve sözleşme verisi**" diyor; FR-RP-01 yalnızca konumu almış. Sözleşme verisinin (kimlik, T.C. no) şifreli `accounts` şemasından Veri paylaşımı'na nasıl geçeceği tasarlanmamış. Ayrıca 01 §2'deki "hız sınırına uyulup uyulmadığını görür" ifadesi hiçbir FR'ye dönüşmemiş.
- **Karar:** **kabul** — FR-RP-05 (sözleşme verisi, denetimli okuma), FR-RP-06 (bölge ihlalleri).

### E4 — Devrilme: telefonla iletişim ve kaza verisi

- **Yer:** 02 §1 16(10) (satır 33), FR-DV-05, FR-NT-02, ADR-012
- **Sorun:** Yönetmelik devrilmede sürücüyle telefonla iletişim istiyor. Desteğe anlık uyarı için bir FR yok (FR-NT-02 yalnızca görev ve filo bandı). Sürücünün telefon numarası hiçbir gereksinimde toplanmıyor. "Kaza verisi" ham telemetride duruyor ve 90 gün sonra siliniyor. Park hâlindeki devrilme (rüzgâr, yaya) ile yolculuk sırasındaki devrilme ayrılmamış.
- **Öneri:** Destek için anlık uyarı FR'si; kaza anındaki telemetri penceresi olay kaydına kopyalansın.
- **Karar:** **kabul** — FR-ID-06 (telefon), FR-IN-03 (anlık destek uyarısı), FR-IN-04 (telemetri penceresi); park/yolculuk devrilmesi ayrıldı.

### E5 — Bölge modeli eksik

- **Yer:** FR-ZN-01 (satır 100), FR-FL-06 (satır 85), 02 §1 16(1) ve 16(11)
- **Sorun:**
  - FR-ZN-01'deki bölge türlerinde "hizmet (izinli) alanı" yok. 16(1)'in 48 saat kuralı, FR-ZN-05 ve 03 §3.1'deki "kiralamaya izinli bölgede" koşulu buna dayanıyor.
  - FR-FL-06 için ilçe sınırları ve ilçe başına izinli araç sayısı hiçbir context'e ait değil. Hangi araçların sayılacağı (depodaki, bakımdaki) tanımsız.
  - 16(11)'deki Kasım–Şubat %40 alt sınırı FR-FL-06'ya geçmemiş.
- **Karar:** **kabul** — Hizmet alanı bölge türü; FR-ZN-08 (ilçe sınırı ve kotası Bölgeler'de); FR-FL-06'ya sayım kuralı ve %40 eklendi.

---

## R — Mevzuat, standart ve lisans riskleri

### R1 — GBFS ters yönde kullanılmış

- **Yer:** 03 §5 (satır 208, 235), 04 §2 (satır 55)
- **Sorun:** Belediyenin bölge verisi "GBFS geofencing_zones" (Published Language) ile içeri alınıyor. GBFS, operatörün dışarıya yayınladığı bir akıştır. Şehirden operatöre bölge ve kural göndermek için MDS'nin Policy ve Geography API'leri var. UKOME'den büyük ihtimalle GeoJSON, KML ya da PDF gelir.
- **Öneri:** İçeri: GeoJSON içe aktarma, referans olarak MDS Policy/Geography. Dışarı: GBFS. Mevcut kodda GBFS içe aktarma var (adım 3.1); 5. aşamada bakılsın.
- **Karar:** **kabul** — İçe aktarma GeoJSON (referans MDS Geography/Policy), GBFS yalnızca dışa yayın. Mevcut kod 5. aşamada.

### R2 — 10 yıllık saklama KVKK ile çatışabilir

- **Yer:** 04 §5 (satır 144–147), ADR-012
- **Sorun:** Yolculuk kaydı konum içeriyorsa 10 yıl uzun bir süre. KVKK'da silme yalnızca talep üzerine değil, işleme amacı bitince de gerekir (periyodik imha). TTK'nın 10 yılı ticari defter ve belgeler için (**hukukçuya doğrulatılmalı**).
- **Öneri:** Süre veri sınıfına göre ayrılsın: fatura, yolculuk özeti, konum geçmişi, olay kaydı. Süresi dolan kişisel veri otomatik anonimleştirilsin.
- **Karar:** **kabul** — ADR-012: veri sınıfına göre saklama ve otomatik imha. Hukukçu doğrulaması risk R-03.

### R3 — 90 gün sonra güzergâh kanıtı kalmıyor

- **Yer:** ADR-012, 01 §2 (satır 41)
- **Sorun:** Şikâyet incelemesi, ters ibraz (chargeback) ve kaza incelemesi 90 günden sonra da gelebilir; ham telemetri o zaman silinmiş olur.
- **Öneri:** Yolculuk kapanırken güzergâh özeti ve mesafe yolculuk kaydına yazılsın.
- **Karar:** **kabul** — FR-RT-11: güzergâh özeti ve mesafe yolculuk kaydına; varsayılan 2 yıl.

### R4 — Lisans politikası seçilen yığınla çelişiyor

- **Yer:** 04 §9 (satır 332), CLAUDE.md "Paketler ve lisans"
- **Sorun:** "Bağımlılıklar MIT, Apache 2.0, BSD ya da EPL uyumlu olmalı" deniyor. Oysa PostGIS GPL-2.0+, RabbitMQ MPL-2.0, k6 AGPL-3.0, Terraform (1.6'dan beri) BUSL-1.1.
- **Öneri:** Politika ikiye ayrılsın: koda bağlanan kütüphaneler (izin verici lisans) ve ayrı süreç olarak çalışan sunucu ve araçlar. PostGIS'in kendi SSS'si, PostGIS'i kullanan yazılıma GPL'in geçmediğini söylüyor.
- **Karar:** **kabul** — ADR-021: iki katmanlı lisans politikası.

### R5 — MassTransit 8'in bakım süresi bitiyor

- **Yer:** ADR-005 (satır 250–257)
- **Sorun:** Resmî duyuruya göre v8'e yamalar "en az 2026 sonuna kadar" planlı; bu inceleme 14 Aralık 2026 tarihli. ADR-005 bunu yalnızca "destek süresi sınırlı" diye geçiyor. Kendi outbox/inbox tablolarımız olduğu için MassTransit'in katkısı taşıma katmanında (topoloji, tüketici, yeniden deneme).
- **Öneri:** ADR-005'e güncel durum ve alternatifler yazılsın: topluluk fork'u OpenTransit, ince bir RabbitMQ.Client katmanı ya da başka bir kütüphane. Karar 5. aşamada.
- **Karar:** **kabul** — ADR-005: taşıma kütüphanesi kararı 5. aşamaya; seçenekler yazıldı. Risk R-08.

---

## T — Teknik tuzaklar (MQTT, PostgreSQL, PostGIS)

### T1 — 24 saatlik kilit komutu aracı kuyruğuna bırakılmamalı

- **Yer:** 04 §4 (satır 121), 04 §6.2 adım 3, ADR-004 (satır 248)
- **Sorun:** Mosquitto'nun klasik kalıcılığı belleği periyodik anlık görüntülerle diske yazar; çökmede son görüntüden sonra kuyruğa giren komutlar kaybolur. Ayrıca cihazın oturum süresi dolarsa kuyruğu silinir; bu süre bağlantı kurulurken belirlenir.
- **Öneri:** Geçidin komut tablosu doğruluk kaynağı olsun; "bağlantı geri geldi"de bekleyen komutlar yeniden gönderilsin, cihaz komut kimliğiyle tekilleştirsin. Aracı tarafında Mosquitto 2.1'in SQLite kalıcılık eklentisi değişiklikleri hemen yazar.
- **Karar:** **kabul** — Komutun doğruluk kaynağı geçidin tablosu; yeniden bağlanmada yeniden gönderim; SQLite eklentisi isteğe bağlı. ADR-004.

### T2 — Lease süresi "kendiliğinden" dolmaz

- **Yer:** 04 §6.1 (satır 184), ADR-006
- **Sorun:** "Araç başına en fazla bir aktif tahsis" kısmi unique indeksle korunuyor. PostgreSQL indeks koşulunda yalnızca IMMUTABLE fonksiyonlara izin veriyor; `now()` kullanılamaz. Süresi dolmuş ama silinmemiş lease, indekste aktif sayılmaya devam eder ve aracı kilitli tutar.
- **Öneri:** Tahsis komutu aynı transaction'da o aracın süresi dolmuş lease'ini temizlesin; yanında periyodik bir temizleyici iş çalışsın.
- **Karar:** **geçersiz** — K1 kararıyla lease kalktı.

### T3 — Bölge setinin dağıtımı ve hız önceliği tanımsız

- **Yer:** ADR-007 (satır 265–271), 04 §6.3 (satır 196–200)
- **Açık sorular:**
  - 3.000 cihaza ayrı ayrı komut mu gidecek, yoksa tek bir kalıcı (retained) yayın konusu mu?
  - Set boyutu (çok sayıda poligon, yüzlerce KB) hücresel ağ ve cihaz belleği için sorun mu?
  - Cihazın bildirdiği set sürümünü güncel sürümle kim karşılaştırıyor: geçit mi, Bölgeler mi?
  - Sunucunun gönderdiği `set_speed_limit`'i kim, ne zaman kaldırır? Cihazdaki bölge mantığıyla hangisi önceliklidir?
  - Geçici kapatmalar (FR-ZN-07) cihaza nasıl iner?
- **Karar:** **kabul** — Kalıcı MQTT konusu, boyut sınırı, sürüm kontrolü geçitte, süreli hız komutu, küçük olan geçerli, geçici kapatma geçerlilik aralığıyla. 04 §6.3.

### T4 — Cihaz kimlik bilgisi için karar yok

- **Yer:** FR-DV-06, NFR-SEC-02, 03 §1.2 (satır 31), ADR-004
- **Sorun:** Yöntem (cihaz başına parola mı, istemci sertifikası / mTLS mi) ve kimlik bilgisinin Mosquitto'ya nasıl yükleneceği (parola dosyası + yeniden yükleme, dinamik güvenlik eklentisi ya da bir kimlik doğrulama eklentisi) kararlaştırılmamış. Sertifika seçilirse yenileme ve iptal süreci de gerekir. "Cihaz kimlik bilgisi üretildi" olayının sahibi yok (bkz. U1). Mevcut kodda cihaz kaydı ve ACL var; 5. aşamada bakılsın.
- **Karar:** **kabul** — ADR-018: cihaz başına parola + TLS + ACL; mTLS sonraki ADR; yükleme yöntemi 5. aşamada.

### T5 — geometry ile geography karışık

- **Yer:** 04 §5 (satır 134–135), FR-ZN-05, FR-ZN-06
- **Sorun:** Bölgeler `geometry(MultiPolygon, 4326)`, Filo `geography` kullanıyor. GPS toleransı (FR-ZN-06) ve "en yakın izinli alan" (FR-ZN-05) metre ister; SRID 4326 geometry derece cinsinden hesaplar. Sorguda geometry'yi geography'ye çevirmek, geometry üzerindeki GiST indeksinin kullanılmasını engeller.
- **Öneri:** Tip seçimi ve metre hesabının yolu (geography, ifade indeksi ya da metrik projeksiyon) tek bir yerde kararlaştırılsın.
- **Karar:** **kabul** — ADR-023: geometry + `(geom::geography)` ifade indeksi; araç konumu geography.

---

## G — İleride çıkacak kurallar

### G1 — Zorla bitişte bitiş anı tanımsız

- **Yer:** FR-RT-08 (satır 118), 03 §2 "Bitiş anı" (satır 106)
- **Sorun:** "Bitiş anı" tanımı yalnızca sürücünün düğmeye bastığı anı kapsıyor. Telefonu kapanan sürücü iki saat sonra destek hattını ararsa ücret neye göre hesaplanır?
- **Öneri:** Destek bitiş anını seçebilsin (ör. son hareket ya da kilitlenme anı); seçim kayda geçsin.
- **Karar:** **kabul** — FR-RT-08: destek bitiş anını adaylardan seçer, nedeni kayda geçer.

### G2 — Görevler kendiliğinden kapanmıyor

- **Yer:** 03 §1.7, 03 §3.2
- **Sorun:** Tetikleyen koşul ortadan kalkınca görev açık kalıyor: uygunsuz park edilen araç kiralanıp taşınıyor ya da "aracı bul" görevinden sonra cihaz yeniden bağlanıyor.
- **Öneri:** Koşul ortadan kalkınca görev "geçersiz" diye kendiliğinden kapansın; tahsis almışsa bıraksın.
- **Karar:** **kabul** — FR-OP-07: koşul kalkınca görev "geçersiz" kapanır, tahsisi bırakır.

### G3 — Saha görevlisi tahsis almadan kilit açabiliyor

- **Yer:** FR-OP-06 (satır 139)
- **Sorun:** Araç fiziksel olarak açıkken "kiralanabilir" görünür; aynı anda bir sürücü onu kiralayabilir.
- **Öneri:** Saha kilit açma komutu, o görevliye ait aktif bir tahsis şartına bağlansın.
- **Karar:** **kabul** — FR-OP-06: saha kilit açma yalnızca tahsis görevlideyken.

### G4 — Inbox dış çağrıyı korumuyor

- **Yer:** FR-PY-04, 04 §8 (satır 310)
- **Sorun:** Inbox yalnızca veritabanındaki etkiyi tekilleştirir, ödeme sağlayıcısına yapılan çağrıyı değil. Sağlayıcı zaman aşımına düşerse işlemin durumu belirsizdir. Sağlayıcı idempotency anahtarını desteklemiyorsa FR-PY-04'teki "hiçbir koşulda iki kez çekilmez" tutmaz.
- **Öneri:** Ödeme ACL'sinin sözleşmesine "yeniden denemeden önce işlem durumunu sorgula" kuralı eklensin; her sağlayıcı adaptörü bunu desteklemek zorunda olsun.
- **Karar:** **kabul** — ADR-024: belirsiz sonuçta durum sorgusu; idempotency anahtarı ya da durum sorgusu zorunlu.

### G5 — Yasal dönemlerin saat dilimi tanımsız

- **Yer:** 02 §1 16(11) ve 16(19), FR-RP-03, CLAUDE.md "C# stili / Zaman"
- **Sorun:** Aylık kaza ve şikâyet raporu, Kasım–Şubat bandı ve fatura dönemi Türkiye saatine göre işler; CLAUDE.md ise her yerde UTC istiyor.
- **Öneri:** Saklama UTC kalsın, dönem sınırları Europe/Istanbul'a göre hesaplansın; kural 04'e yazılsın.
- **Karar:** **kabul** — NFR-OPS-05: UTC saklama, dönemler Europe/Istanbul; 04 §5.

---

## S — Süreç ve doküman düzeni

### S1 — Tek bir "açık riskler" listesi yok

- **Yer:** 04 §10 (satır 334–341)
- **Sorun:** Açık maddeler dokümanlara dağılmış; bazıları 04 §10'a taşınmamış:
  - Yönetmelik madde numaralarının resmî metinle karşılaştırılması (02 §6, satır 214)
  - 10 yıllık saklamanın doğrulanması (04 §5)
  - İBB'nin 1.000 araç şartının hâlâ geçerli olup olmadığı (01, satır 33)
  - Üreticinin cihazda bölge değerlendirmesini destekleyip desteklemediği (ADR-007)
  - U-Net web servisinin biçimi (02 §1)
- **Öneri:** 04'e ya da ayrı bir dosyaya "Açık riskler" tablosu: madde, sahibi, hangi aşamada kapanacağı.
- **Karar:** **kabul** — 04 §11 açık riskler tablosu (R-01…R-08).

### S2 — Bazı kararların ADR'si yok

- **Yer:** 04 girişi ("her önemli seçim bir ADR"), 04 §4, §6.2, §9
- **Sorun:** Şunlar ADR değil:
  - `202` + durum sorgulama (04 §4)
  - MassTransit'in hazır outbox'ı yerine kendi outbox/inbox tablolarımız (gerekçe yok)
  - İki ayrı süreli bitiş (04 §6.2)
  - Cihaz protokolü (M1) ve cihaz kimlik doğrulaması (T4)
  - U-Net'in yeri (03 §3.4) ve test stratejisi (bir yetkinlik hedefi; 04 §9'da ADR sütunu "—")
- **Karar:** **kabul** — ADR-014…020 eklendi (202, outbox/inbox, iki süre, cihaz protokolü, cihaz kimliği, U-Net, test).

### S3 — Başarı ölçütü 2 karşılanamıyor

- **Yer:** 01 §5 (satır 98), 01 §2, FR-ZN-07 (satır 106), 04 §3 (satır 108)
- **Sorun:** "Kıyı Mobilite'nin bir günü" geçici bölge kapatmayı ve şikâyet incelemesini içeriyor; ama FR-ZN-07'nin önceliği "Sonra". 04 yalnızca cihaz simülatörü tanımlıyor; sürücü, saha ve operasyon aktörlerini API üzerinden oynatacak bir senaryo sürücüsü yok.
- **Öneri:** FR-ZN-07'nin önceliği yükseltilsin ya da ölçüt daraltılsın. Simülatörün kapsamı (cihaz + aktörler) 04'e yazılsın.
- **Karar:** **kabul** — FR-ZN-07 "Temel" oldu; simülatöre senaryo sürücüsü eklendi (04 §3).

### S4 — "Her operatör için çekirdek" ile Türkiye'ye özgü kurallar arasındaki duruş yazılmamış

- **Yer:** 01 §3 (satır 46), 02 §2 (satır 60)
- **Sorun:** U-Net, UKOME, filo bandı ve T.C. no core'un içinde. 02 §2'deki "Core'u benimseyen geliştirici" paydaşından NFR-OPS-03 ve NFR-MNT-01 dışında gereksinim çıkmamış.
- **Öneri:** İki seçenekten biri açıkça yazılsın: "mevzuat profili" (ayar + adaptör, ülkeye göre değişir) ya da "core şimdilik Türkiye'ye özel".
- **Karar:** **kabul (mevzuat profili)** — ADR-022, 01 §3 üçüncü ilke, NFR-MNT-02, [TR] işaretleri. Proje sahibinin son onayına bırakıldı.

### S5 — 5. aşamada CLAUDE.md ve ARCHITECTURE.md ile çatışmalar çıkacak

- **Yer:** CLAUDE.md (proje), ARCHITECTURE.md
- **Sorun:**
  - CLAUDE.md'deki Redis kuralları (ADR-008 Redis'i kaldırıyor).
  - "Durum değiştiren modüller arası iletişim yalnızca integration event ile" kuralı (ADR-006 bir istisna getiriyor).
  - Proje özetindeki modül listesi (yeni: Hesap, Saha operasyonu, Olay kaydı, Veri paylaşımı; Keycloak).
  - "ARCHITECTURE.md tek doğruluk kaynağı" ifadesi: K numaraları ile ADR numaraları iki ayrı karar kaydı oluyor.
  - ARCHITECTURE.md yetkinlik tablosu (bkz. M5).
- **Not:** CLAUDE.md güncellenene kadar her oturum eski kurallara göre çalışır.
- **Karar:** **kabul** — 04 §10'da liste; CLAUDE.md ve ARCHITECTURE.md 5. aşamada güncellenecek.

---

## N — Küçük düzeltmeler

### N1 — Başlıklar ve 01'in güncelliği

- 01–03'ün "Durum" satırı hâlâ "proje sahibinin onayını bekliyor" diyor; 1–3 onaylandı.
- 01 §4'ün 02 §1 tarafından geçersiz kılındığı 01'de işaretli değil.
- 01'deki "önerilen düzeltme" notu (300 → 1.000) kapanmamış. 02 §1 8(1)(ç) yönetmeliğin 250 dediğini ekliyor; 1.000'in kaynağı hâlâ doğrulanmamış bir haber.
- 01'de Y11 yok; Y1'in rol listesinde "destek" yok (FR-ID-04'te var); 01 §2'deki ekip tablosunda destek/çağrı merkezi yok.
- 03 §5 ("Eski tasarımda bu rol Kiralama'daydı", satır 240) ve 04 §10 eski tasarıma atıf yapıyor; 01 ise eski kodun 5. aşamaya kadar yok sayılacağını söylüyor.
- **Karar:** **kabul** — Durum satırları, 01 §4 yönlendirmesi, filo notu (250 yasal, 1.000 seçim), Y11, destek rolü düzeltildi; 03'ten eski tasarım atıfları kaldırıldı (04 §10 bilerek kalıyor).

### N2 — Sayılar

- 03 §5 (satır 241) "beş context ondan veri alıyor" diyor; haritada 6 (Filo, Bölgeler, Veri paylaşımı, Kiralama, Saha, Olay kaydı), olay tablosunda 7 (+ Bildirim).
- 04 §6.1 (satır 184) "3. ve 6. adım arasında" diyor; diyagramın numaralandırmasında tahsis 4. adım, doğrusu "4. ile 6. adım arası".
- 04 §6.5 (satır 213) "yasal pencere (10 dk) aşılmadan önce alarm" diyor; §8 (satır 314) "alarm 10 dk'da çalar".
- **Karar:** **kabul** — Sayılar düzeltildi (7 context, tek transaction diyagramı, alarm 7. dakika).

### N3 — 02 §4 kapasite tablosu

- "Cihaz mesajı / sn (ortalama)" satırındaki ~35 ve ~120 aslında yoğun saat değerleri:
  - Yoğun saat, açılış: 90 yolculuk × 0,2 + 910 park ÷ 60 ≈ 33 msg/sn. 1. yıl sonu: 360 × 0,2 + 2.640 ÷ 60 ≈ 116.
  - Gün ortalaması, açılış: (36.000 yolculuk-dk × 12 + 1.404.000 park-dk × 1) ÷ 86.400 ≈ 21 msg/sn; günde ≈1,8 milyon satır.
  - Gün ortalaması, 1. yıl sonu: (144.000 × 12 + 4.176.000) ÷ 86.400 ≈ 68 msg/sn; günde ≈5,9 milyon satır.
  - Tablo 3 ve 10 milyon diyor: tahmin güvenli tarafta, ama etiket yanlış.
- U-Net tahmininin (0,5 / 2 milyon) büyük kısmı tanımsız "park hareketleri"nden geliyor. Yolculukta 3 dakikada bir + bitiş yalnızca ≈15 bin (açılış) ve ≈60 bin (1. yıl sonu) gönderim ediyor. "Konum değişimi" için bir eşik (deadband) tanımlanmalı; yoksa GPS sapması park hâlindeki her raporu "değişim" yapar.
- Parkta 60 sn'de bir rapor pil için iyimser. Yönetmelik zaten "her konum değişiminde" diyor: hareketle tetiklenen rapor + seyrek bir yaşam sinyali daha gerçekçi.
- **Karar:** **kabul** — 02 §4 yeniden hesaplandı (hareketle tetiklenen park raporu + 5 dk yaşam sinyali); U-Net mesafe eşiği 25 m.

### N4 — Ortak dil kendi kuralını çiğniyor

- **Yer:** 03 §2 ("aynı kavram her yerde aynı adla geçer")
- "Olay" hem domain event (🟧) hem olay kaydı (incident) için kullanılıyor.
- "Bildirim" hem Bildirim context'i, hem U-Net bildirimi (03 §7 "Bildirim kuyruğu"), hem de "Batarya bildirildi".
- Aynı olayın iki adı var: "Batarya bildirildi" / "Batarya değişti", "Konum alındı" / "Konum değişti", "Araç serbest bırakıldı" / "Tahsis bırakıldı".
- "Tahsilat" için iki İngilizce karşılık var: Capture / Charge.
- "Kimlik" hem context adı, hem cihaz kimliği, hem kimlik bilgisi (credential), hem T.C. kimlik no.
- **Karar:** **kabul** — "Vaka" (incident), "gönderim" (U-Net), tek olay adları, Capture, "cihaz kimlik bilgisi". 03 §2.

### N5 — Tek tek tutarsızlıklar

- NFR-SEC-01 "her uç nokta rolle korunur" diyor; GBFS (FR-GB-01) herkese açık.
- 03 §2 "Kiralama, ücretin kesilmesine kadar süren süreçtir" diyor; ama Kiralama tahsilat olaylarını dinlemiyor (03 §6).
- 03 §1.3'te "Araç serbest bırakıldı" faturadan sonra geliyor; 04 §6.2'de tahsis bitişte, ödemeden bağımsız bırakılıyor.
- 03 §7'de Komut için "bir kez teslim" yazıyor; QoS 1 en az bir kez teslim eder, doğrusu "bir kez uygulanır". 02 §2'de cihaz komutların "doğru sırayla" gelmesini bekliyor ama komut sırası için bir FR yok.
- 03 §7 "Borçlu sürücü kiralayamaz" kuralını Ödeme'nin Borç aggregate'ine yazıyor; kural aslında Kimlik'te, olayla (gecikmeli) uygulanıyor.
- **Karar:** **kabul** — NFR-SEC-01'e GBFS istisnası; Kiralama tanımı yolculuğun kapanmasıyla bitiyor; tahsis bitişte bırakılıyor; "bir kez uygulanır"; borç kuralı Hesap'ta.

---

## Doğrulama notları

**Kaynakla kontrol edilenler:**

- PostgreSQL: partition'lı tabloda PK kuralı ve indeks koşulunda IMMUTABLE şartı (resmî belgeler).
- Mosquitto: klasik kalıcılığın periyodik olduğu (kaynak kod, `src/loop.c`) ve SQLite kalıcılık eklentisi (resmî belge).
- MassTransit v8 bakım takvimi (resmî v9 duyurusu).
- Lisanslar: RabbitMQ (MPL 2.0 geçiş duyurusu), PostGIS (resmî SSS), k6 (README ve topluluk yanıtı), Terraform (HashiCorp duyurusu).
- Mevcut telemetri tablosu: `TelemetryIngestion.cs` migration'ı, satır 77–80.
- 02 §4'ün aritmetiği yeniden hesaplandı (N3).

**Kontrol edilmeyenler (uzman gerekir):**

- e-Arşiv zorunluluğu ve KDV ayrıntısı (E2).
- KVKK periyodik imha ve TTK süresinin yolculuk verisine uygulanması (R2).
- Hazır IoT modüllerinin protokol desteği (M1, T3).
- Yönetmelik madde numaraları (02'nin kendi notu; S1).

## Kaynaklar

- [PostgreSQL — Table Partitioning (Limitations)](https://www.postgresql.org/docs/current/ddl-partitioning.html)
- [PostgreSQL — CREATE INDEX](https://www.postgresql.org/docs/current/sql-createindex.html)
- [Mosquitto — SQLite persistence](https://mosquitto.org/documentation/persistence/sqlite/)
- [MassTransit v9 duyurusu](https://masstransit.io/introduction/v9-announcement)
- [OpenTransit: MassTransit v8 fork'u](https://dev.to/nakib/introducing-opentransit-a-free-open-source-fork-of-masstransit-v8-2eb3)
- [RabbitMQ'nun MPL 2.0'a geçişi](https://groups.google.com/g/rabbitmq-users/c/Ex8a2vHTw7I)
- [PostGIS — GPL SSS](https://postgis.net/documentation/faq/gpl-license/)
- [k6 lisansı (AGPLv3)](https://community.grafana.com/t/k6-licensing-agplv3/99686)
- [HashiCorp'un BUSL'a geçişi](https://hashicorp.com/blog/hashicorp-adopts-business-source-license)

## Proje sahibinin notları

_Genel notlar buraya; bulguya özgü notlar ilgili "Karar" satırına._

**2026-12-15 (Claude):** Kararlar proje sahibinin isteğiyle Claude tarafından verildi ve 01–04'e işlendi. Proje sahibinin özellikle onaylaması gereken üç karar: K1 (tek transaction: Filo ile Kiralama/Saha aynı veritabanına bağlanır), M5 (Keycloak korunuyor, kendi JWT kodu ve kanıtı gidiyor), S4 (mevzuat profili).
