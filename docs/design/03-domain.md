# 03 — Alan modelleme

**Aşama:** 3/5 (Vizyon → Gereksinimler → **Alan modelleme** → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Onaylandı (2026-12-14); inceleme bulgularıyla güncellendi (2026-12-15, [review-01-04.md](review-01-04.md))
**Girdi:** [01-vision.md](01-vision.md), [02-requirements.md](02-requirements.md)

Bu aşama alanı *iş diliyle* modeller: hangi olaylar olur, hangi kurallar onları tetikler, hangi sınırlar içinde tutarlı kalırlar. Teknoloji, modülün mü servisin mi olacağı, veritabanı ve mesajlaşma 4. aşamanın işidir.

**Yöntem:**
1. Tek kişilik bir **event storming**: önce büyük resim, sonra süreç seviyesi.
2. Bounded context'lerin çıkarılması.
3. Bir context map.

Normalde event storming alan uzmanlarıyla yapılan bir atölyedir. Burada "alan uzmanı" 02'deki gereksinimler ve yönetmeliktir.

---

## 1. Event storming: büyük resim

Olaylar geçmiş zamandadır ve zaman sırasıyla, akışlara göre gruplanmıştır. Her akışın yanında hangi gereksinimleri karşıladığı yazılı.

**Gösterim:**
- 🟧 **Olay:** bir şey oldu.
- 🟦 **Komut:** biri bir şey istedi.
- 🟪 **Politika:** "X olunca Y yap" kuralı.
- 🟨 **Aktör:** komutu veren kişi ya da sistem.
- 🟥 **Sıcak nokta:** çözülmesi gereken çatışma ya da belirsizlik.

### 1.1 Sürücünün katılımı (FR-ID-01…03, FR-ID-06, FR-ID-07, FR-PY-08)
🟨 Sürücü → 🟦 Giriş yap (kimlik sağlayıcıda) → 🟦 Hesap aç → 🟧 *Hesap açıldı* → 🟦 Telefonu doğrula → 🟧 *Telefon doğrulandı* → 🟦 Sözleşmeyi onayla → 🟧 *Sözleşme onaylandı (sürüm v)* → 🟦 Yaşını doğrula → 🟧 *Yaş doğrulandı* / 🟧 *Yaş reddedildi* → 🟦 Ödeme yöntemi ekle → 🟧 *Ödeme yöntemi eklendi*

🟪 **Kiralamaya uygunluk:** sözleşme onaylı + yaş uygun + telefon doğrulanmış + geçerli ödeme yöntemi + açık borç yok.

### 1.2 Aracın hizmete girmesi (FR-FL-01, FR-FL-05, FR-DV-06)
🟨 Operasyon → 🟦 Aracı kaydet → 🟧 *Araç kaydedildi* → 🟦 Cihaz eşle → 🟧 *Cihaz araca eşlendi* → 🟧 *Cihaz kimlik bilgisi üretildi* (Cihaz iletişimi) → 🟨 Saha → 🟦 Aracı sahaya yerleştir → 🟧 *Araç hizmete verildi*

🟪 Batarya eşiğin (%20) altındaysa hizmete verilemez.

🟦 Cihazı değiştir → 🟧 *Cihaz değişti* → eski cihazın kimlik bilgisi iptal edilir, yenisi üretilir.

### 1.3 Kiralama: mutlu yol (FR-RT-01…04, FR-RT-11, FR-PY-02, FR-PY-03)
🟨 Sürücü → 🟦 Aracı kirala → 🟧 *Kiralama istendi* + 🟧 *Araç tahsis edildi* (aynı anda) → 🟧 *Ön provizyon alındı* → 🟦 Kilidi aç (cihaza) → 🟧 *Kilit açıldı (cihaz onayı)* → 🟧 *Yolculuk başladı*

… yolculuk sürer, cihaz konum gönderir …

🟨 Sürücü → 🟦 Yolculuğu bitir → 🟧 *Bitiş kabul edildi* (bitiş anı sabitlendi) → 🟦 Kilitle (cihaza) → 🟧 *Kilitlendi (cihaz onayı)* → 🟧 *Yolculuk bitti* + 🟧 *Tahsis bırakıldı* (aynı anda) → 🟧 *Ücret hesaplandı* → 🟧 *Ödeme tahsil edildi* → 🟧 *Fatura kesildi*

Tahsis yolculuk bitince bırakılır; araç, ödemenin sonucunu beklemeden yeniden kiralanabilir.

### 1.4 Kiralama: aksayan yollar
- 🟧 *Ön provizyon reddedildi* → 🟧 *Kiralama iptal edildi* + 🟧 *Tahsis bırakıldı*
- 🟧 *Kilit açma zaman aşımına uğradı* / 🟧 *Cihaz kilit açmayı reddetti* → 🟧 *Kiralama başarısız* + 🟧 *Tahsis bırakıldı* → 🟧 *Provizyon bırakıldı*
- 🟧 *Kilit onayı geç geldi* (kiralama zaten başarısız) → 🟪 Telafi: kilitle → 🟧 *Telafi kilidi gönderildi*
- 🟧 *Bitiş reddedildi (bölge)*: sürücüye neden ve en yakın izinli alan döner, yolculuk sürer (FR-ZN-05)
- 🟧 *Bitiş anında konum eski* → 🟦 Konum iste (cihaza) → 🟧 *Taze konum alındı* → normal bitiş kontrolü. Ya da 🟧 *Taze konum gelmedi* → 🟧 *Bitiş kabul edildi (konum doğrulanamadı)* → 🟪 Kontrol görevi aç (FR-RT-09)
- 🟧 *Kilit onayı gelmedi* → 🟧 *Yolculuk çevrimdışı bitti* + 🟧 *Tahsis bırakıldı*. Ücret yine bitiş anına göre. 🟪 Araç kilitlenene kadar "kilit bekliyor" (FR-RT-05)
- 🟧 *Cihaz kilitlemeyi reddetti (hareket ediyor)* → 🟪 Araç durunca kilit yeniden denenir (FR-DV-07)
- 🟧 *Bitişten sonra hareket algılandı* → 🟪 Operasyonu uyar + vaka aç (FR-RT-10)
- 🟨 Destek → 🟦 Yolculuğu zorla bitir (bitiş anı seçilerek) → 🟧 *Yolculuk zorla bitirildi* (FR-RT-08)
- 🟧 *Ücret provizyona yaklaştı* → 🟦 Ek provizyon al → 🟧 *Ek provizyon alındı* / 🟧 *Ek provizyon reddedildi* (FR-PY-09)
- 🟧 *Tahsilat başarısız* → 🟧 *Borç kaydedildi* → 🟪 Borçlu sürücü kiralamaya uygun değildir

### 1.5 Yolculuk sırasında bölge ve devrilme (FR-ZN-03, FR-DV-05, FR-RP-06, FR-IN-03)
Cihaz, yüklü bölge setine göre kendisi karar verir (04 ADR-007):
- 🟧 *Kısıtlı bölgeye yaklaşıldı* → sesli uyarı
- 🟧 *Kısıtlı bölgeye girildi* → kademeli yavaşlama
- 🟧 *Kısıtlı bölgeden çıkıldı* → sınır kalkar

Sunucu aynı kuralı konumlarla bağımsız olarak denetler: 🟧 *Konum değişti* → 🟪 Bölge denetimi → 🟧 *Bölge ihlali tespit edildi* → 🟦 Hız sınırı uygula (cihaza, süreli).

Devrilme:
- 🟧 *Devrilme algılandı (yolculukta)* → 🟧 *Kaza vakası açıldı* → 🟪 Desteği anında uyar (telefon numarasıyla) → 🟪 Muayene görevi aç
- 🟧 *Devrilme algılandı (park hâlinde)* → 🟪 "Aracı kaldır" görevi aç; sürücüyle iletişim yok

### 1.6 Cihaz ve bağlantı (FR-DV-01…04)
- 🟧 *Telemetri alındı* → 🟧 *Son durum güncellendi* · 🟧 *Tekrarlanan mesaj atlandı* · 🟧 *Eski mesaj geçmişe yazıldı*
- 🟧 *Cihaz bağlantısı koptu* → 🟧 *Cihaz bağlantısı geri geldi* → 🟧 *Çevrimdışı konumlar alındı* → 🟪 Bekleyen komutlar yeniden gönderilir
- 🟦 Komut gönder → 🟧 *Komut gönderildi* → 🟧 *Komut onaylandı* / 🟧 *Komut reddedildi (neden)* / 🟧 *Komutun süresi doldu*
- 🟧 *Bölge seti yayınlandı* → 🟪 Cihazlara yeni set dağıtılır → cihaz telemetride yüklü set sürümünü bildirir

### 1.7 Saha operasyonu (FR-OP-01…07)
🟪 Otomatik görev politikaları (FR-OP-04):

| Tetikleyen olay | Koşul | Görev | Son tarih | Kendiliğinden kapanır (FR-OP-07) |
|---|---|---|---|---|
| *Batarya değişti* | Kiralamada değil ve batarya < eşik | Batarya değişimi | Ayarlanabilir | Batarya eşiğin üstüne çıkarsa |
| *Uygunsuz park vakası açıldı* (destek) ya da operasyon kararı | — | Toplama | [TR] **2 saat** | Araç kiralanıp taşınırsa |
| *Konum değişti* | Hizmet alanı dışında, konum taze | Geri getirme | [TR] **48 saat** | Araç hizmet alanına dönerse |
| *Cihaz bağlantısı koptu* | Kiralamada değil, ayarlanan süreden uzun | Aracı bul | Ayarlanabilir | Bağlantı geri gelirse |
| *Bitiş kabul edildi (konum doğrulanamadı)* | — | Kontrol | Ayarlanabilir | Taze konum izinli alandaysa |
| *Kaza vakası açıldı* | — | Muayene | Ayarlanabilir | Hayır |
| *Devrilme algılandı (park hâlinde)* | — | Aracı kaldır | Ayarlanabilir | Araç dik konuma gelirse |

Görev akışı:

🟨 Operasyon → 🟦 Görev ata → 🟧 *Görev atandı* → 🟨 Saha → 🟦 Görevi üstlen → 🟧 *Görev üstlenildi* + 🟧 *Araç tahsis edildi* (aynı anda) → 🟦 Görevi tamamla → 🟧 *Görev tamamlandı* + 🟧 *Tahsis bırakıldı, hizmet durumu X* (aynı anda)

- 🟧 *Görevin son tarihi yaklaştı* / 🟧 *Görevin son tarihi geçti* → 🟪 Operasyonu uyar (FR-NT-02)
- 🟨 Saha → 🟦 Kilidi aç: yalnızca araç bu görevliye tahsisliyken (FR-OP-06)

### 1.8 Veri paylaşımı ve raporlama (FR-RP-01…06, FR-GB-01)
- 🟧 *Konum değişti* → 🟪 U-Net sıklık kuralı (yolculukta 3 dk, bitişte 10 dk içinde, park hâlinde değişim eşiğini aşınca) → 🟧 *U-Net gönderimi kuyruğa alındı* → 🟧 *U-Net gönderimi yapıldı* / 🟧 *U-Net gönderimi gecikti*
- 🟧 *Yolculuk başladı* → 🟪 Sözleşme verisi U-Net'e (FR-RP-05)
- 🟧 *Bölge ihlali tespit edildi* → raporlanabilir kayıt (FR-RP-06)
- 🟧 *Ay kapandı* (Europe/Istanbul) → 🟧 *Aylık kaza ve şikâyet raporu üretildi*

### 1.9 Sıcak noktalar 🟥

Storming'in asıl çıktısı bunlar. Her biri §3'te bir karara bağlanır.

| # | Sıcak nokta | Neden sorun |
|---|---|---|
| S1 | **Aracı kim "tutuyor"?** Kiralama da saha görevi de aynı aracı istiyor | "Görevdeki araç kiralanamaz" (FR-OP-03) ile "çift kiralama yok" (FR-RT-02) **aynı değişmez**: araç aynı anda tek bir sahibe ait. Bu değişmez tek bir yerde korunmalı |
| S2 | **Araç durumunun sahibi kim?** Filo, kiralama, saha ve cihaz iletişimi aynı "durum" alanını değiştirmek istiyor | Dört yazan tek bir alan = çakışan güncellemeler |
| S3 | Aynı araç için birden fazla otomatik görev | Saha ekibi aynı araca iki kez gider |
| S4 | Çevrimdışı biten yolculukta araç nerede? | Son bilinen konum eski olabilir; 48 saat kuralı yanlış tetiklenebilir |
| S5 | U-Net gönderimi ham telemetri mi, yolculuk olayı mı? | Sorumluluğun hangi context'te olduğunu belirler |
| S6 | Bitiş anında konum eskiyse bitiş izni neye göre verilir? | Sürücü bitiremez ve ödemeye devam eder (FR-RT-05 ile FR-ZN-05 çatışır) |
| S7 | Çevrimdışı biten araç fiziksel olarak açık | Sürücü binmeye devam edebilir; kilit hareket eden araca ulaşabilir |

## 2. Ortak dil (ubiquitous language)

Kod İngilizce, dokümanlar Türkçe. Aynı kavram her yerde aynı adla geçer.

| Türkçe | Kod (İngilizce) | Anlamı |
|---|---|---|
| Araç | Vehicle | Kiralanan fiziksel scooter |
| Cihaz | Device | Araçtaki IoT modülü; araçla eşlenir ama ayrı bir kavramdır (cihaz değiştirilebilir) |
| Cihaz kimlik bilgisi | Device credential | Cihazın aracıya bağlanırken kullandığı gizli bilgi |
| Tahsis | Allocation | Aracın o anda **kime ait olduğu**: bir kiralamaya ya da bir göreve. Aynı anda en fazla bir tane |
| Tahsis fazı | Allocation phase | Kiralama tahsisinin aşaması: `reserved` (kilit açılmadı) ya da `on_trip` |
| Kiralama | Rental | Sürücünün aracı istemesinden yolculuğun kapanmasına kadarki süreç. Ücret ve tahsilat Ödeme'nin işi |
| Yolculuk | Trip | Kiralamanın, kilit açılmasından bitişe kadarki kısmı |
| Bitiş anı | End time | Sürücünün bitir'e bastığı an (zorla bitişte destek seçer); ücret buna göre hesaplanır |
| Kilit bekliyor | Lock pending | Yolculuğu bitmiş ama telemetrisi hâlâ "kilitsiz" diyen araç |
| Bölge | Zone | Belediyenin çizdiği alan ve kuralları |
| Hizmet alanı | Service area | Operatörün çalışmaya izinli olduğu bölge |
| Bölge seti | Zone set | Bir anda yürürlükte olan bölgelerin sürümlü bütünü |
| Görev | Task | Saha ekibinin bir araç üzerinde yapacağı iş |
| Son tarih | Due by | Görevin bitmesi gereken an |
| Provizyon | Authorization | Karttan tutarı çekmeden bloke etme |
| Tahsilat | Capture | Gerçek para çekimi |
| Borç | Debt | Başarısız tahsilattan kalan tutar |
| Vaka | Incident | Kaza, hasar ya da şikâyet kaydı |
| Olay | Event | Alanda olmuş bir şey (event storming'in turuncu notu) |
| Bildirim | Notification | Bir kişiye giden mesaj (e-posta, SMS, push). U-Net'e giden veri "gönderim"dir, bildirim değildir |
| Kiralamaya uygun | Eligible to rent | Sürücünün kiralama yapabilmesi için gereken koşulların tümü (FR-ID-07) |
| Hizmette | In service | Aracın filoda aktif olması (kiralanabilir olmasından farklı) |

Aynı olay tek adla anılır: *Konum değişti* (filtrelenmiş konum), *Batarya değişti*, *Tahsis bırakıldı*.

## 3. Sıcak noktaların çözümü

### 3.1 S1 + S2: Tahsis ve araç durumu

Üç yol değerlendirildi:

| Yol | Nasıl çalışır | Bedeli |
|---|---|---|
| **A. Tek tahsis, Filo'da (seçilen)** | "Araç aynı anda en fazla bir sahibe ait" değişmezi **Filo**'daki tek bir kavramda (tahsis) tutulur. Kiralama da görev de aracı Filo'dan tahsis ederek alır. Tahsis ve sahibin kaydı **birlikte** oluşur: ya ikisi ya hiçbiri | Kiralama ve saha, araç alırken Filo'ya bağlıdır (04 ADR-006) |
| B. Her context kendi kilidini tutar | Kiralama kendi "açık kiralama" kısıtını, saha kendi "açık görev" kısıtını tutar. Diğerini olaylarla öğrenir | Aynı saniyede gelen iki istekte yarış kalır; biri sonradan geri alınır ("kilit açıldı, sonra iptal oldu") |
| C. Kiralama her zaman kazanır | Görev aracı yalnızca "yumuşak" işaretler | Bakımdaki arızalı bir araç kiralanabilir hâle gelir; güvenlik sorunu |

**Neden A:** FR-RT-02 ve FR-OP-03 aynı değişmezin iki yüzü. Bir değişmez, bir sınırın içinde korunur.

**Tahsisle birlikte değişenler:** Tahsisin bırakılması ile aracın yeni hizmet durumu (ör. bakımda) **tek adımda** değişir. Aksi hâlde arızalı araç arada kiralanabilir görünür (FR-OP-03).

**Araç durumu (S2):** Tek bir "durum" alanı yerine araç durumu **bileşenlerden türetilir**. Her bileşenin tek bir sahibi vardır:

| Bileşen | Sahibi | Değerler | Filo'ya nasıl gelir |
|---|---|---|---|
| Hizmet durumu | Filo | hizmette, depoda, bakımda, hizmet dışı | Filo'nun kendi verisi |
| Tahsis ve fazı | Filo | yok · kiralama(id, `reserved` / `on_trip`) · görev(id) | Filo'nun kendi verisi; faz değişimini Kiralama tahsisle aynı yoldan yapar |
| Bağlantı | Cihaz iletişimi | çevrimiçi, çevrimdışı (son görülme) | *Bağlantı koptu / geri geldi* olayı |
| Konum (doğrulukla), batarya, kilit durumu | Cihaz iletişimi | son değerler ve zamanları | *Konum değişti*, *Batarya değişti* olayları; kilit durumu konumla birlikte gelir |

**Kiralanabilir mi?** = hizmette **ve** tahsis yok **ve** çevrimiçi **ve** kilitli **ve** batarya ≥ eşik **ve** hizmet alanında **ve** başlangıca izinli bölgede.

**Kilit bekliyor** (S7) ayrı bir alan değildir: "tahsis yok ve kilit durumu = kilitsiz" türetmesidir. Telemetride kilit durumu "kilitli" olunca kendiliğinden kalkar. Komut onayına değil, aracın bildirdiği duruma bağlıdır.

**MDS durumu** (`available`, `reserved`, `on_trip`, `non_operational`, `non_contactable`...) bu bileşenlerden hesaplanan bir görünümdür. Filo, türetilmiş durum her değiştiğinde **durum geçmişi**ne bir satır yazar (FR-FL-02). MDS iç modelimiz değil, dışarıya konuşulan bir dildir (§5).

### 3.2 S3: Görevlerin birleştirilmesi
- Bir araçta **aynı türden** en fazla bir açık görev olabilir. Aynı tetikleyici tekrar gelirse yeni görev açılmaz.
- Farklı türde açık görevler bir arada durabilir. Saha uygulaması bunları aynı ziyarette gösterir.
- Görev, saha görevlisi **üstlendiğinde** aracı tahsis eder, oluşturulduğunda değil. "Düşük batarya" görevi açıldı diye araç hemen kiralanamaz hâle gelmez; zaten kiralanabilirlik kuralından (batarya ≥ eşik) düşer.
- Tetikleyen koşul kalkınca otomatik görev "geçersiz" diye kapanır (§1.7 son sütun).

### 3.3 S4: Çevrimdışı bitişten sonra
Çevrimdışı biten yolculukta konum **son bilinen konum** olarak işaretlenir ve yaşı saklanır. "Hizmet alanı dışında" görevi (48 saat) yalnızca konum taze olduğunda açılır; konum eskiyse "aracı bul" ya da "kontrol" görevi açılır.

### 3.4 S5: U-Net gönderimi
U-Net'e konum akışı ve yolculuğa bağlı sözleşme verisi gider (yönetmelik 16(2)). Bu iş, konum ve yolculuk olaylarını dinleyen ayrı bir **Veri paylaşımı** context'inindir. Kiralama U-Net'i bilmez.

### 3.5 S6: Eski konumla bitiş
1. Bitiş isteğinde aracın son konumunun yaşına bakılır. Eşik ayarlanabilir; varsayılan 15 sn.
2. Konum eskiyse cihazdan anlık konum istenir ve kısa bir süre (varsayılan 5 sn) beklenir.
3. Taze konum gelirse normal bölge kontrolü yapılır.
4. Gelmezse bitiş **kabul edilir**: yolculuk "konum doğrulanamadı" diye işaretlenir, kontrol görevi açılır. Sürücünün telefon konumu yalnızca kanıt olarak kaydedilir; izin kararına girmez, çünkü telefon konumu değiştirilebilir.

Gerekçe: Bitiremeyen sürücü para ödemeye devam eder (NFR-AVL-01). Yanlış yere bırakılmış bir aracın bedeli bir saha görevidir, sürücünün ödemeye devam etmesi değil.

### 3.6 S7: Çevrimdışı biten araç açık
- Kilit, aracın bildirdiği duruma bağlanır (§3.1 "kilit bekliyor").
- Cihaz hareket hâlinde kilidi reddeder; sistem araç durunca yeniden dener (FR-DV-07).
- Geri gelen konumlar bitişten sonra hareket gösterirse *Bitişten sonra hareket algılandı* olayı çıkar: operasyon uyarılır, vaka açılır (FR-RT-10). Ek ücret otomatik alınmaz.

## 4. Bounded context'ler

| Context | Sorumluluğu | Tür | Gereksinimler |
|---|---|---|---|
| **Kimlik doğrulama** | Giriş, oturum, token, roller | Genel (hazır çözüm) | FR-ID-01, FR-ID-04 |
| **Hesap** (Accounts) | Sürücü hesabı, telefon, sözleşme onayı ve verisi, yaş, kiralamaya uygunluk | Destekleyici | FR-ID-02, 03, 05, 06, 07 |
| **Filo** (Fleet) | Araç kaydı, cihaz eşleme, hizmet durumu, **tahsis**, türetilmiş araç durumu ve geçmişi, filo bandı | **Çekirdek** | FR-FL-*, FR-OP-03, FR-RT-02 |
| **Cihaz iletişimi** (Device Connectivity) | Cihaz kimlik bilgisi, telemetri alma, tekrar ve sıra, son durum, bağlantı takibi, komut teslimi, bölge seti dağıtımı | **Çekirdek** | FR-DV-* |
| **Bölgeler** (Geofencing) | Bölge setleri ve sürümleri, ilçe sınırları ve kotaları, kural değerlendirme, sunucu tarafı bölge denetimi | **Çekirdek** | FR-ZN-*, FR-RP-06 |
| **Kiralama** (Rentals) | Kiralama süreci ve durum makinesi, bitiş anı, eski konum kuralı, çevrimdışı ve zorla bitiş, güzergâh özeti | **Çekirdek** | FR-RT-* |
| **Ödeme** (Billing) | Fiyat planı ve sürümü, ödeme yöntemi token'ı, provizyon ve ek provizyon, ücret, tahsilat, fatura, borç, iade | Destekleyici | FR-PY-* |
| **Saha operasyonu** (Field Operations) | Görev, atama, otomatik görev politikaları, son tarihler | **Çekirdek** | FR-OP-* |
| **Vaka** (Incidents) | Kaza, hasar, şikâyet kaydı; kaza anı telemetri penceresi | Destekleyici | FR-IN-*, FR-DV-05 |
| **Veri paylaşımı** (Data Sharing) | U-Net gönderimi, aylık rapor, GBFS yayını | Destekleyici | FR-RP-*, FR-GB-*, FR-ZN-04 |
| **Bildirim** (Notifications) | Şablon ve kanal; sürücüye, operasyona ve desteğe bildirim | Genel | FR-NT-*, FR-IN-03 |

**Tür ne demek:**
- **Çekirdek:** Bu core'un asıl değerini taşır. Tasarım ve test emeği buraya gider.
- **Destekleyici:** Gerekli, alana özel ama basit.
- **Genel:** Her sistemde benzerdir; mümkünse hazır çözüm.

**Bilerek birleştirilmeyenler:**
- *Kiralama + Ödeme:* Ödeme kuralları (provizyon, borç, iade) kiralamadan bağımsız değişir. Sağlayıcı değişimi kiralamayı etkilememeli.
- *Filo + Cihaz iletişimi:* Cihaz iletişimi sürekli mesaj alır, Filo iş kararları verir. Yük profilleri ve değişme nedenleri farklı.
- *Vaka + Saha:* Vakayı destek açar, görevi saha yapar. Bir kaza bir muayene görevi doğurur, ama ikisi aynı şey değil.
- *Kimlik doğrulama + Hesap:* Giriş ve token her sistemde aynıdır (hazır çözüm); sözleşme, yaş ve uygunluk bu alana özgüdür.

**Mevzuat profili:** [TR] işaretli kurallar (yaş eşiği, T.C. kimlik no, filo bandı, U-Net, yasal son tarihler) ilgili context'te kalır, ama değerleri ve dış adaptörleri Türkiye profilinden gelir (NFR-MNT-02).

## 5. Context map

```mermaid
flowchart LR
    subgraph Dis["Dış sistemler"]
        DEV[Scooter cihazı]
        PAY[Ödeme sağlayıcısı]
        INV[e-Fatura sağlayıcısı]
        UNET[U-Net]
        BEL[Belediye bölge verisi]
        AGE[Yaş doğrulama]
        CH[E-posta / SMS / push]
        PUB[Üçüncü taraf uygulamalar]
    end

    AUTH[Kimlik doğrulama]
    ACC[Hesap]
    FL[Filo]
    DC[Cihaz iletişimi]
    GF[Bölgeler]
    RT[Kiralama]
    BI[Ödeme]
    FO[Saha operasyonu]
    IN[Vaka]
    DS[Veri paylaşımı]
    NT[Bildirim]

    DEV <-->|ACL: core cihaz protokolü / üretici adaptörü| DC
    PAY <-->|ACL| BI
    INV <-->|ACL| BI
    AGE -->|ACL| ACC
    BEL -->|ACL: GeoJSON içe aktarma| GF
    DS -->|Conformist: U-Net biçimi| UNET
    DS -->|Published Language: GBFS| PUB
    NT -->|ACL| CH
    AUTH -->|Published Language: OIDC| ACC

    FL -->|cihaz eşlendi / değişti| DC
    GF -->|bölge seti| DC
    DC -->|konum, batarya, kilit, bağlantı| FL
    DC -->|konum| GF
    DC -->|konum| DS
    DC -->|komut sonucu| RT
    DC -->|komut sonucu| FO
    DC -->|devrilme| IN
    DC -->|devrilme, bağlantı| FO
    GF -->|süreli hız komutu| DC
    RT -->|kilit komutları, konum isteği| DC
    FO -->|saha kilit komutları| DC

    ACC -->|kiralamaya uygun mu?| RT
    BI -->|ödeme yöntemi, borç| ACC
    FL -->|tahsis| RT
    FL -->|tahsis| FO
    GF -->|başlangıç ve bitiş izni| RT
    RT -->|kiralama istendi, yolculuk olayları| BI
    BI -->|provizyon sonucu| RT
    RT -->|yolculuk olayları| DS
    ACC -->|sözleşme verisi| DS
    RT -->|konum doğrulanamadı, bitişten sonra hareket| FO
    RT -->|bitişten sonra hareket| IN
    IN -->|kaza, uygunsuz park| FO
    IN -->|kaza, şikâyet| DS
    GF -->|bölge ihlali, bölge seti| DS
    RT & BI & FO & IN --> NT
```

**İlişki türleri:**
- **ACL (Anti-Corruption Layer):** Dış dünyanın modeli içeri sızmasın diye bir çeviri katmanı. Her dış sağlayıcının önünde bir tane var (NFR-OPS-03). Belediyenin bölge verisi GeoJSON olarak içeri alınır ve bizim modelimize çevrilir; alan adları için referans MDS Geography/Policy'dir.
- **Published Language:** İki tarafın da uyduğu ortak bir standart. Dışarıya GBFS ile yayın yapılır; oturum açma OIDC ile.
- **Conformist:** Karşı tarafın biçimine uyarız, çünkü pazarlık şansımız yok. U-Net'in biçimini İdare belirliyor.
- **Upstream → downstream:** Oklar bu yönde. Ok başındaki context, yukarıdaki context'in yayınladığı olayları ya da cevapları kullanır.

**Dikkat çeken iki şey:**
1. **Filo merkezde.** Hem Kiralama hem Saha aracı Filo'dan tahsis ediyor (§3.1).
2. **Cihaz iletişimi en çok bağlantısı olan context.** Yedi context ondan veri alıyor (Filo, Bölgeler, Veri paylaşımı, Kiralama, Saha, Vaka, dolaylı olarak Bildirim). Ondan çıkan olayların sözleşmesi en dikkatli tasarlanacak arayüz.

## 6. Context'ler arası olaylar

Yalnızca context sınırını geçen olaylar. Senkron okumalar (uygunluk, bölge izni, araç bilgisi) ve tahsis bu tabloda değil; 04 §4'te.

| Yayınlayan | Olay | Dinleyenler |
|---|---|---|
| Hesap | Hesap açıldı | Bildirim (hoş geldin) |
| Hesap | Sözleşme onaylandı | Veri paylaşımı (sözleşme verisinin hazır olduğu) |
| Filo | Araç kaydedildi · cihaz eşlendi · cihaz değişti | Cihaz iletişimi (kimlik bilgisi, eşleme) |
| Filo | Araç durumu değişti (türetilmiş, MDS görünümüyle) | Saha, Veri paylaşımı |
| Cihaz iletişimi | Cihaz kimlik bilgisi üretildi / iptal edildi | Filo (cihaz hazır) |
| Cihaz iletişimi | Konum değişti (filtrelenmiş; doğruluk ve kilit durumuyla) | Filo, Bölgeler, Veri paylaşımı, Kiralama (bitişten sonra hareket) |
| Cihaz iletişimi | Batarya değişti | Filo, Saha |
| Cihaz iletişimi | Bağlantı koptu / geri geldi | Filo, Kiralama, Saha |
| Cihaz iletişimi | Devrilme algılandı (yolculukta / park hâlinde) | Vaka, Saha |
| Cihaz iletişimi | Komut onaylandı / reddedildi / süresi doldu | Komutu isteyen context |
| Bölgeler | Bölge seti yayınlandı | Cihaz iletişimi (dağıtım), Veri paylaşımı |
| Bölgeler | Bölge ihlali tespit edildi | Veri paylaşımı |
| Kiralama | Kiralama istendi | Ödeme (provizyon) |
| Kiralama | Yolculuk başladı / bitti (çevrimdışı, zorla ve konumu doğrulanamamış bitiş dahil) | Ödeme, Veri paylaşımı, Bildirim, Saha (konum doğrulanamadı) |
| Kiralama | Kiralama başarısız / iptal edildi | Ödeme (provizyonu bırak) |
| Kiralama | Bitişten sonra hareket algılandı | Vaka, Saha, Bildirim |
| Ödeme | Provizyon alındı / reddedildi | Kiralama |
| Ödeme | Ödeme yöntemi eklendi / silindi | Hesap (uygunluk) |
| Ödeme | Tahsil edildi / tahsilat başarısız / iade edildi | Bildirim |
| Ödeme | Borç oluştu / kapandı | Hesap (uygunluk) |
| Saha | Görev oluşturuldu / son tarihi yaklaştı / geçti / tamamlandı / geçersiz | Bildirim |
| Vaka | Vaka açıldı (kaza, hasar, şikâyet; uygunsuz park dahil) / kapandı | Saha (muayene, toplama), Veri paylaşımı, Bildirim (kaza → destek) |
| *Herhangi biri* → Cihaz iletişimi | Komut istendi (kilit aç, kilitle, hız sınırı, sesli uyarı, konum iste) | Cihaz iletişimi |

Tahsisin bırakılması ve aracın hizmet durumu Filo'nun içinde, sahibiyle aynı adımda değişir (04 ADR-006); bu yüzden olay olarak gezmez. Değişikliğin sonucu *Araç durumu değişti* olayıyla dışarı duyurulur.

## 7. Aggregate'ler (taslak)

Her context'in değişmezlerini koruyan ana kavramlar. Ayrıntılı alanlar uygulama sırasında.

| Context | Aggregate | Koruduğu değişmez |
|---|---|---|
| Hesap | Hesap | Sözleşme sürümü onaylı, yaş kuralı, telefon doğrulanmış; uygunluk tek yerde |
| Filo | Araç | Hizmet durumu geçişleri; **en fazla bir tahsis**; tahsisin bırakılması ile hizmet durumu birlikte değişir |
| Cihaz iletişimi | Cihaz | Son durum yalnızca daha yeni `(epoch, seq)` ile ilerler; bir cihaz bir araca eşli |
| Cihaz iletişimi | Komut | Bir kez uygulanır (cihaz komut kimliğiyle tekilleştirir), tek sonuç, süre dolumu |
| Bölgeler | Bölge seti | Yayınlanan set değişmez; yeni sürüm yeni set |
| Kiralama | Kiralama | Durum makinesi; bitiş anı bir kez sabitlenir |
| Ödeme | Ödeme işlemi | Tahsilat ≤ alınan provizyonların toplamı; fark borç olur; aynı tahsilat bir kez |
| Ödeme | Borç | Açık ya da kapalı; değişimi Hesap'a olayla bildirilir (uygunluk kuralı Hesap'ta) |
| Saha | Görev | Durum makinesi; araç başına türünde tek açık görev |
| Vaka | Vaka | Araç/yolculuk/sürücü bağlantısı; kaza anı telemetri penceresi |
| Veri paylaşımı | U-Net gönderim kuyruğu | Her gönderim en az bir kez gider; gecikme ölçülür |

## 8. İzlenebilirlik kontrolü

02'deki her FR bir context'e atanmış mı?

- FR-ID-01, 04 → Kimlik doğrulama · FR-ID-02, 03, 05, 06, 07 → Hesap
- FR-FL → Filo (FR-ZN-08'in verisi Bölgeler'de)
- FR-DV → Cihaz iletişimi (FR-DV-05'in kaydı Vaka'da)
- FR-ZN → Bölgeler (FR-ZN-04: gönderim Veri paylaşımı)
- FR-RT → Kiralama (FR-RT-02'nin değişmezi Filo'da)
- FR-PY → Ödeme
- FR-OP → Saha (FR-OP-03'ün değişmezi Filo'da)
- FR-RP, FR-GB → Veri paylaşımı (FR-RP-06'nın tespiti Bölgeler'de)
- FR-NT → Bildirim
- FR-IN → Vaka (FR-IN-03'ün uyarısı Bildirim'de)

Sahipsiz gereksinim yok. İki gereksinimin değişmezi kendi context'inin dışında, Filo'da: FR-RT-02 ve FR-OP-03. Bu bilinçli bir karar (§3.1).

## 9. Sonraki aşamaya açık sorular

Hepsi 4. aşamada cevaplandı (04 ADR-001, 006, 007, 015, 019).
