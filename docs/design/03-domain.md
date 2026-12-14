# 03 — Alan modelleme

**Aşama:** 3/5 (Vizyon → Gereksinimler → **Alan modelleme** → Sistem tasarımı → Mevcut kodla karşılaştırma)
**Durum:** Taslak, proje sahibinin onayını bekliyor
**Tarih:** 2026-12-14
**Girdi:** [01-vision.md](01-vision.md), [02-requirements.md](02-requirements.md)

Bu aşama alanı *iş diliyle* modeller: hangi olaylar olur, hangi kurallar onları tetikler, hangi sınırlar içinde tutarlı kalırlar. Teknoloji, modülün mü servisin mi olacağı, veritabanı ve mesajlaşma 4. aşamanın işidir.

Yöntem: tek kişilik bir **event storming** (büyük resim + süreç seviyesi), ardından bounded context'lerin çıkarılması ve bir context map. Normalde alan uzmanlarıyla yapılan bir atölyedir. Burada "alan uzmanı" 02'deki gereksinimler ve yönetmeliktir.

---

## 1. Event storming: büyük resim

Olaylar geçmiş zamandadır ve zaman sırasıyla, akışlara göre gruplanmıştır. Her akışın yanında hangi gereksinimleri karşıladığı yazılı.

**Gösterim:**
- 🟧 **Olay:** bir şey oldu.
- 🟦 **Komut:** biri bir şey istedi.
- 🟪 **Politika:** "X olunca Y yap" kuralı.
- 🟨 **Aktör:** komutu veren kişi ya da sistem.
- 🟥 **Sıcak nokta:** çözülmesi gereken çatışma ya da belirsizlik.

### 1.1 Sürücünün katılımı (FR-ID-01…03, FR-PY-02)
🟨 Sürücü → 🟦 Kayıt ol → 🟧 *Sürücü kaydoldu* → 🟦 Sözleşmeyi onayla → 🟧 *Sözleşme onaylandı (sürüm v)* → 🟦 Yaşını doğrula → 🟧 *Yaş doğrulandı* / 🟧 *Yaş reddedildi* → 🟦 Ödeme yöntemi ekle → 🟧 *Ödeme yöntemi eklendi*

🟪 **Kiralamaya uygunluk:** Sözleşme onaylı + yaş ≥ 15 + geçerli ödeme yöntemi + borç yok → sürücü *kiralamaya uygun* olur.

### 1.2 Aracın hizmete girmesi (FR-FL-01, FR-FL-05)
🟨 Operasyon → 🟦 Aracı kaydet → 🟧 *Araç kaydedildi* → 🟧 *Cihaz kimlik bilgisi üretildi* → 🟨 Saha → 🟦 Aracı sahaya yerleştir → 🟧 *Araç hizmete verildi*

🟪 Batarya < %20 ise hizmete verilemez (yönetmelik 16(17)).

### 1.3 Kiralama: mutlu yol (FR-RT-01…04, FR-PY-02, FR-PY-03)
🟨 Sürücü → 🟦 Aracı kirala → 🟧 *Kiralama istendi* → 🟧 *Araç kiralamaya ayrıldı* → 🟧 *Ödeme ön provizyonu alındı* → 🟦 Kilidi aç (cihaza) → 🟧 *Kilit açıldı (cihaz onayı)* → 🟧 *Yolculuk başladı*

… yolculuk sürer, cihaz konum gönderir …

🟨 Sürücü → 🟦 Yolculuğu bitir → 🟧 *Bitiş kabul edildi* (bitiş anı sabitlendi) → 🟦 Kilitle (cihaza) → 🟧 *Kilitlendi (cihaz onayı)* → 🟧 *Yolculuk bitti* → 🟧 *Ücret hesaplandı* → 🟧 *Ödeme tahsil edildi* → 🟧 *Fatura kesildi* → 🟧 *Araç serbest bırakıldı*

### 1.4 Kiralama: aksayan yollar (FR-RT-01, FR-RT-05, FR-RT-08, FR-ZN-05, FR-PY-06)
- 🟧 *Ön provizyon reddedildi* → 🟧 *Kiralama iptal edildi* → 🟧 *Araç serbest bırakıldı*
- 🟧 *Kilit açma zaman aşımına uğradı* / 🟧 *Cihaz kilit açmayı reddetti* → 🟧 *Kiralama başarısız* → 🟧 *Provizyon bırakıldı* → 🟧 *Araç serbest bırakıldı*
- 🟧 *Kilit onayı geç geldi* (kiralama zaten başarısız) → 🟪 Telafi: kilitle → 🟧 *Telafi kilidi gönderildi*
- 🟧 *Bitiş reddedildi (bölge)*: sürücüye neden ve en yakın izinli alan döner, yolculuk sürer
- 🟧 *Kilit onayı gelmedi* → 🟧 *Yolculuk çevrimdışı bitti* → ücret yine bitiş anına göre → 🟪 Cihaz geri gelince kilitlenmeli
- 🟨 Destek → 🟦 Yolculuğu zorla bitir → 🟧 *Yolculuk zorla bitirildi*
- 🟧 *Tahsilat başarısız* → 🟧 *Borç kaydedildi* → 🟪 Borçlu sürücü kiralamaya uygun değildir

### 1.5 Yolculuk sırasında bölge (FR-ZN-03, FR-DV-05)
🟧 *Konum alındı* → 🟪 Bölge değerlendirmesi →
- 🟧 *Kısıtlı bölgeye yaklaşıldı* → 🟦 Sesli uyarı ver → 🟧 *Uyarı verildi*
- 🟧 *Kısıtlı bölgeye girildi* → 🟦 Hızı kademeli düşür → 🟧 *Hız sınırı uygulandı*
- 🟧 *Kısıtlı bölgeden çıkıldı* → 🟦 Hız sınırını kaldır → 🟧 *Hız sınırı kaldırıldı*

🟧 *Devrilme algılandı* → 🟧 *Kaza adayı kaydedildi* → 🟪 Sürücüyle iletişime geç (destek)

### 1.6 Cihaz ve bağlantı (FR-DV-01…04)
🟧 *Telemetri alındı* → 🟧 *Son durum güncellendi* · 🟧 *Tekrarlanan mesaj atlandı* · 🟧 *Eski mesaj geçmişe yazıldı*
🟧 *Cihaz bağlantısı koptu* → 🟧 *Cihaz bağlantısı geri geldi* → 🟧 *Çevrimdışı konumlar alındı*
🟦 Komut gönder → 🟧 *Komut gönderildi* → 🟧 *Komut onaylandı* / 🟧 *Komut reddedildi* / 🟧 *Komutun süresi doldu*

### 1.7 Saha operasyonu (FR-OP-01…06)
🟪 Politikalar (otomatik görev üretimi, FR-OP-04):

| Tetikleyen olay | Koşul | Görev | Son tarih |
|---|---|---|---|
| *Batarya bildirildi* | Kiralamada değil ve batarya < eşik | Batarya değişimi | Ayarlanabilir (yasal değil) |
| *Uygunsuz park bildirildi* (operasyon, vatandaş şikâyeti) | — | Toplama | **2 saat** (16(13)) |
| *Araç izinli alan dışında park edildi* (ör. çevrimdışı bitiş) | — | Geri getirme | **48 saat** (16(1)) |
| *Cihaz bağlantısı koptu* | Kiralamada değil, X saatten uzun sürdü | Aracı bul | Ayarlanabilir |
| *Kaza adayı kaydedildi* | — | Muayene | Ayarlanabilir |

🟨 Operasyon → 🟦 Görev ata → 🟧 *Görev atandı* → 🟨 Saha → 🟦 Görevi üstlen → 🟧 *Araç göreve ayrıldı* → 🟦 Görevi tamamla → 🟧 *Görev tamamlandı* → 🟧 *Araç serbest bırakıldı* (ya da 🟧 *Araç bakıma alındı*)

🟧 *Görevin son tarihi yaklaştı* / 🟧 *Görevin son tarihi geçti* → 🟪 Operasyonu uyar (FR-NT-02)

### 1.8 Veri paylaşımı ve raporlama (FR-RP-01…04, FR-GB-01)
🟧 *Konum alındı* → 🟪 U-Net sıklık kuralı (yolculukta 3 dk, bitişte 10 dk içinde, park halinde her değişimde) → 🟧 *U-Net bildirimi kuyruğa alındı* → 🟧 *U-Net bildirimi gönderildi* / 🟧 *U-Net bildirimi gecikti*
🟧 *Ay kapandı* → 🟧 *Aylık kaza ve şikâyet raporu üretildi*

### 1.9 Sıcak noktalar 🟥

Storming'in asıl çıktısı bunlar. Her biri §3'te bir karara bağlanır.

| # | Sıcak nokta | Neden sorun |
|---|---|---|
| S1 | **Aracı kim "tutuyor"?** Kiralama da saha görevi de aynı aracı istiyor. Sürücü kilidi açarken saha görevlisi aynı aracı üstlenebilir | "Görevdeki araç kiralanamaz" (FR-OP-03) ile "çift kiralama yok" (FR-RT-02) **aynı değişmez**: araç aynı anda tek bir sahibe ait. Bu değişmez tek bir yerde korunmalı |
| S2 | **Araç durumunun sahibi kim?** Filo, kiralama, saha ve bağlantı aynı "durum" alanını değiştirmek istiyor | Dört yazan tek bir alan = çakışan güncellemeler, kimsenin tam bilmediği kurallar |
| S3 | Aynı araç için birden fazla otomatik görev (düşük batarya + uygunsuz park) | Saha ekibi aynı araca iki kez gider |
| S4 | Çevrimdışı biten yolculukta araç nerede? | Son bilinen konum eski olabilir; 48 saat kuralı yanlış tetiklenebilir |
| S5 | U-Net bildirimi ham telemetri mi, yolculuk olayı mı? | Hangi context'in sorumluluğunda olduğunu belirler |

## 2. Ortak dil (ubiquitous language)

Kod İngilizce, dokümanlar Türkçe. Aynı kavram her yerde aynı adla geçer.

| Türkçe | Kod (İngilizce) | Anlamı |
|---|---|---|
| Araç | Vehicle | Kiralanan fiziksel scooter |
| Cihaz | Device | Araçtaki IoT modülü; araçla 1:1 ama ayrı bir kavram (cihaz değiştirilebilir) |
| Tahsis | Vehicle allocation | Aracın o anda **kime ait olduğu**: bir kiralamaya ya da bir göreve. Aynı anda en fazla bir tane |
| Kiralama | Rental | Sürücünün aracı istemesinden ücretin kesilmesine kadarki süreç |
| Yolculuk | Trip | Kiralamanın, kilit açılmasından bitişe kadarki kısmı |
| Bitiş anı | End time | Sürücünün bitir'e bastığı an; ücret buna göre hesaplanır, kilit onayına göre değil |
| Bölge | Zone | Belediyenin çizdiği alan ve kuralları |
| Bölge seti | Zone set | Bir anda yürürlükte olan bölgelerin sürümlü bütünü |
| Görev | Task | Saha ekibinin bir araç üzerinde yapacağı iş |
| Son tarih | Due by | Görevin yasal ya da operasyonel olarak bitmesi gereken an |
| Provizyon | Pre-authorization | Karttan tutarı çekmeden bloke etme |
| Tahsilat | Capture / Charge | Gerçek para çekimi |
| Borç | Debt | Başarısız tahsilattan kalan tutar |
| Olay kaydı | Incident | Kaza, hasar ya da şikâyet kaydı |
| Kiralamaya uygun | Eligible to rent | Sürücünün kiralama yapabilmesi için gereken koşulların tümü |
| Hizmette | In service | Aracın filoda aktif olması (kiralanabilir olmasından farklı) |

## 3. Sıcak noktaların çözümü

### 3.1 S1 + S2: Tahsis ve araç durumu

Burada üç yol değerlendirildi:

| Yol | Nasıl çalışır | Bedeli |
|---|---|---|
| **A. Tek tahsis, filoda (seçilen)** | "Araç aynı anda en fazla bir sahibe ait" değişmezi **Filo**'daki tek bir kavramda (tahsis) tutulur. Kiralama da görev de aracı Filo'dan *tahsis ederek* alır. Tahsis ya tamamen olur ya hiç olmaz. Kiralama "araç benim mi?" sorusunu kendisi cevaplamaz | Kiralama ve saha, araç alırken Filo'ya senkron sorar. Filo bu yüzden kritik yolda |
| B. Her context kendi kilidini tutar | Kiralama kendi "açık kiralama" kısıtını, saha kendi "açık görev" kısıtını tutar. Diğerini olaylarla öğrenir | İkisinin arasında bir yarış penceresi kalır (sürücü ve görevli aynı saniyede). Telafi gerekir: biri sonradan geri alınır. Kullanıcı açısından "kilit açıldı, sonra iptal oldu" |
| C. Kiralama her zaman kazanır | Görev aracı yalnızca "yumuşak" işaretler. Kiralama gelirse görev bekler | Bakımdaki arızalı bir araç kiralanabilir hâle gelir; güvenlik sorunu |

**Neden A:** FR-RT-02 ve FR-OP-03 aynı değişmezin iki yüzü. Bir değişmez, bir sınırın içinde korunur (DDD'nin temel kuralı). Kıyı Mobilite'nin ölçeğinde (§4, 02) senkron bir tahsis çağrısı darboğaz değildir.

**Araç durumu (S2):** Tek bir "durum" alanı yerine araç durumu **bileşenlerden türetilir**. Her bileşenin tek bir sahibi vardır:

| Bileşen | Sahibi | Değerler |
|---|---|---|
| Hizmet durumu | Filo | hizmette, bakımda, hizmet dışı |
| Tahsis | Filo | yok, kiralama(id), görev(id) |
| Bağlantı | Cihaz iletişimi | çevrimiçi, çevrimdışı (son görülme) |
| Batarya, konum | Cihaz iletişimi | son değerler |

**Kiralanabilir mi?** = hizmette **ve** tahsis yok **ve** çevrimiçi **ve** batarya ≥ eşik **ve** kiralamaya izinli bölgede.

MDS durumu (`available`, `reserved`, `on_trip`, `non_operational`, `non_contactable`...) da bu bileşenlerden **hesaplanan bir görünümdür**. MDS'yi kendi iç modelimiz yapmıyoruz, onu dışarıya konuşulan bir dil olarak kullanıyoruz (§5).

### 3.2 S3: Görevlerin birleştirilmesi
- Bir araçta **aynı türden** en fazla bir açık görev olabilir. Aynı tetikleyici tekrar gelirse yeni görev açılmaz.
- Farklı türde açık görevler bir arada durabilir. Saha uygulaması bunları aynı ziyarette gösterir. Görevin son tarihi en sıkı kuraldan gelir.
- Görev, saha görevlisi **üstlendiğinde** aracı tahsis eder, oluşturulduğunda değil. Böylece "düşük batarya" görevi açıldı diye araç hemen kiralanamaz hâle gelmez. Araç zaten kiralanabilirlik kuralından (batarya ≥ eşik) düşer.

### 3.3 S4: Çevrimdışı bitiş
Çevrimdışı biten yolculukta konum, **son bilinen konum** olarak işaretlenir ve eski konumun yaşı da saklanır. "İzinli alan dışında" görevi (48 saat) yalnızca konum taze olduğunda açılır. Konum eskiyse "aracı bul" görevi açılır.

### 3.4 S5: U-Net bildirimi
U-Net'e yolculuk olayları değil, konum akışı gider (yönetmelik 16(2)). Bu yüzden U-Net, cihaz konumlarını ve yolculuk başlangıç/bitiş olaylarını dinleyen ayrı bir **Veri paylaşımı** context'inin işidir. Kiralama, U-Net'i bilmez.

## 4. Bounded context'ler

| Context | Sorumluluğu | Tür | Gereksinimler |
|---|---|---|---|
| **Kimlik** (Identity) | Hesap, rol, sözleşme onayı, yaş doğrulama, kiralamaya uygunluk | Genel | FR-ID-* |
| **Filo** (Fleet) | Araç kaydı, hizmet durumu, **tahsis**, türetilmiş araç durumu, filo bandı | **Çekirdek** | FR-FL-*, FR-OP-03, FR-RT-02 |
| **Cihaz iletişimi** (Device Connectivity) | Telemetri alma, tekrar ve sıra, son durum, bağlantı takibi, komut teslimi | **Çekirdek** | FR-DV-* |
| **Bölgeler** (Geofencing) | Bölge setleri ve sürümleri, kural değerlendirme, yolculuk sırasında bölge takibi ve hız kararı | **Çekirdek** | FR-ZN-* |
| **Kiralama** (Rentals) | Kiralama süreci ve durum makinesi, bitiş anı, çevrimdışı ve zorla bitiş | **Çekirdek** | FR-RT-* |
| **Ödeme** (Billing) | Fiyat planı, provizyon, ücret, tahsilat, fatura, borç, iade | Destekleyici | FR-PY-* |
| **Saha operasyonu** (Field Operations) | Görev, atama, otomatik görev politikaları, son tarihler | **Çekirdek** | FR-OP-* |
| **Olay kaydı** (Incidents) | Kaza, hasar, şikâyet kaydı ve durumu | Destekleyici | FR-IN-*, FR-DV-05 |
| **Veri paylaşımı** (Data Sharing) | U-Net bildirimi, aylık rapor, MDS ve GBFS yayını | Destekleyici | FR-RP-*, FR-GB-*, FR-ZN-04 |
| **Bildirim** (Notifications) | Şablon ve kanal; sürücüye ve operasyona bildirim | Genel | FR-NT-* |

**Tür ne demek:**
- **Çekirdek:** Bu core'un asıl değerini taşır. Tasarım ve test emeği buraya gider.
- **Destekleyici:** Gerekli, alana özel ama basit.
- **Genel:** Her sistemde benzerdir; mümkünse hazır çözüm.

**Bilerek birleştirilmeyenler:**
- *Kiralama + Ödeme:* Ödeme kuralları (provizyon, borç, iade) kiralamadan bağımsız değişir. Sağlayıcı değişimi kiralamayı etkilememeli.
- *Filo + Cihaz iletişimi:* Cihaz iletişimi saniyede yüzlerce mesaj alır. Filo ise iş kararları verir. Yük profilleri ve değişme nedenleri farklı.
- *Olay kaydı + Saha:* Olay kaydını destek açar, görevi saha yapar. Bir kaza bir muayene görevi doğurur, ama ikisi aynı şey değil.

## 5. Context map

```mermaid
flowchart LR
    subgraph Dis["Dış sistemler"]
        DEV[Scooter cihazı]
        PAY[Ödeme sağlayıcısı]
        UNET[U-Net]
        BEL[Belediye bölge verisi / GBFS]
        AGE[Yaş doğrulama]
        CH[E-posta / SMS / push]
    end

    ID[Kimlik]
    FL[Filo]
    DC[Cihaz iletişimi]
    GF[Bölgeler]
    RT[Kiralama]
    BI[Ödeme]
    FO[Saha operasyonu]
    IN[Olay kaydı]
    DS[Veri paylaşımı]
    NT[Bildirim]

    DEV <-->|ACL: MQTT protokolü| DC
    PAY <-->|ACL| BI
    AGE -->|ACL| ID
    BEL -->|Published Language: GBFS| GF
    DS -->|Conformist: U-Net biçimi| UNET
    NT -->|ACL| CH

    DC -->|konum, batarya, bağlantı| FL
    DC -->|konum| GF
    DC -->|konum| DS
    DC -->|komut sonucu| RT
    GF -->|hız komutu isteği| DC
    RT -->|kilit komutu isteği| DC

    ID -->|kiralamaya uygun mu?| RT
    FL -->|tahsis| RT
    FL -->|tahsis| FO
    GF -->|bitiş izni| RT
    RT -->|yolculuk bitti| BI
    BI -->|borç| ID
    RT -->|yolculuk olayları| DS
    FL -->|araç durumu| FO
    DC -->|bağlantı koptu, devrilme| FO
    DC -->|devrilme| IN
    IN -->|kaza, şikâyet| DS
    RT & BI & FO --> NT
```

**İlişki türleri:**
- **ACL (Anti-Corruption Layer):** Dış dünyanın modeli (MQTT payload'ı, ödeme sağlayıcısının API'si) içeri sızmasın diye bir çeviri katmanı. Her dış sağlayıcının önünde bir tane var. NFR-OPS-03'ü bu karşılar.
- **Published Language:** İki tarafın da uyduğu ortak bir standart. Bölge verisinde bu standart GBFS `geofencing_zones`.
- **Conformist:** Karşı tarafın biçimine uyarız, çünkü pazarlık şansımız yok. U-Net'in biçimini İdare belirliyor.
- **Upstream → downstream:** Diyagramdaki oklar bu yönde. Ok başındaki context, yukarıdaki context'in yayınladığı olayları ve cevapları kullanır.

**Dikkat çeken iki şey:**
1. **Filo artık merkezde.** Hem kiralama hem saha aracı Filo'dan tahsis ediyor (§3.1). Eski tasarımda bu rol Kiralama'daydı.
2. **Cihaz iletişimi en çok bağlantısı olan context.** Beş context ondan veri alıyor. Bu yüzden ondan çıkan olayların sözleşmesi (§6) en dikkatli tasarlanacak arayüz.

## 6. Context'ler arası olaylar (ilk liste)

Yalnızca context sınırını geçen olaylar. İç olaylar 4. aşamada.

| Yayınlayan | Olay | Dinleyenler |
|---|---|---|
| Kimlik | Sürücü kiralamaya uygun oldu / uygunluğunu kaybetti | Kiralama (okuma) |
| Filo | Araç tahsis edildi / tahsis bırakıldı | Saha, Veri paylaşımı |
| Filo | Araç hizmete verildi / bakıma alındı / hizmetten çıktı | Saha, Veri paylaşımı |
| Cihaz iletişimi | Konum değişti (filtrelenmiş) | Filo, Bölgeler, Veri paylaşımı |
| Cihaz iletişimi | Batarya değişti | Filo, Saha |
| Cihaz iletişimi | Bağlantı koptu / geri geldi | Filo, Kiralama, Saha |
| Cihaz iletişimi | Devrilme algılandı | Olay kaydı, Saha, Bildirim |
| Cihaz iletişimi | Komut onaylandı / reddedildi / süresi doldu | Komutu isteyen context |
| Bölgeler | Bölge seti yayınlandı | Veri paylaşımı |
| Bölgeler | Yolculuktaki aracın bölge kuralı değişti | Kiralama, Bildirim |
| Kiralama | Yolculuk başladı / bitti (çevrimdışı ve zorla bitiş dahil) | Ödeme, Veri paylaşımı, Bildirim |
| Kiralama | Kiralama başarısız / iptal edildi | Ödeme (provizyon bırak) |
| Ödeme | Provizyon alındı / reddedildi | Kiralama |
| Ödeme | Tahsil edildi / tahsilat başarısız / iade edildi | Bildirim, Kimlik (borç) |
| Saha | Görev oluşturuldu / son tarihi yaklaştı / geçti / tamamlandı | Bildirim, Filo (bakım sonucu) |
| Olay kaydı | Olay açıldı / kapandı | Veri paylaşımı |
| *Herhangi biri* → Cihaz iletişimi | Komut istendi (kilit aç, kilitle, hız sınırı, sesli uyarı) | Cihaz iletişimi |

## 7. Aggregate'ler (taslak)

Her context'in değişmezlerini koruyan ana kavramlar. Ayrıntılı alanlar 4. aşamada.

| Context | Aggregate | Koruduğu değişmez |
|---|---|---|
| Kimlik | Kullanıcı | Sözleşme sürümü onaylı, yaş ≥ 15, rol yetkileri |
| Filo | Araç | Hizmet durumu geçişleri; **en fazla bir tahsis** |
| Cihaz iletişimi | Cihaz | Son durum yalnızca daha yeni (epoch, seq) ile ilerler |
| Cihaz iletişimi | Komut | Bir kez teslim, tek sonuç, süre dolumu |
| Bölgeler | Bölge seti | Yayınlanan set değişmez; yeni sürüm yeni set |
| Kiralama | Kiralama | Durum makinesi; bitiş anı bir kez sabitlenir |
| Ödeme | Ödeme işlemi | Provizyon ≥ tahsilat; aynı tahsilat bir kez |
| Ödeme | Borç | Borçlu sürücü kiralayamaz |
| Saha | Görev | Durum makinesi; araç başına türünde tek açık görev |
| Olay kaydı | Olay | Araç/yolculuk/sürücü bağlantısı |
| Veri paylaşımı | Bildirim kuyruğu | Her bildirim en az bir kez gider; gecikme ölçülür |

## 8. İzlenebilirlik kontrolü

02'deki her FR bir context'e atanmış mı?

- FR-ID → Kimlik
- FR-FL → Filo
- FR-DV → Cihaz iletişimi (FR-DV-05'in kayıt kısmı Olay kaydına gider)
- FR-ZN → Bölgeler (FR-ZN-04: yayın Veri paylaşımı)
- FR-RT → Kiralama (FR-RT-02'nin değişmezi Filo'da)
- FR-PY → Ödeme
- FR-OP → Saha (FR-OP-03'ün değişmezi Filo'da)
- FR-RP, FR-GB → Veri paylaşımı
- FR-NT → Bildirim
- FR-IN → Olay kaydı

Sahipsiz gereksinim yok. İki gereksinimin değişmezi kendi context'inin dışında, Filo'da: FR-RT-02 ve FR-OP-03. Bu bilinçli bir karar (§3.1).

## 9. Sonraki aşamaya açık sorular

| Soru | Aşama |
|---|---|
| 10 context: modül mü, ayrı servis mi? Hangileri birlikte dağıtılır? (02 §4: ölçek küçük) | 4 |
| Tahsis çağrısı senkron mu (Filo API), yoksa komut/cevap mesajı mı? Tutarlılık nasıl garanti edilir? | 4 |
| Bölge takibi ve hız kararı cihazda mı, sunucuda mı? (02 §6) | 4 |
| Olayların teslim garantisi (outbox, idempotent tüketici) | 4 |
| Kiralamaya uygunluğu Kiralama her istekte mi sorar, yoksa bir kopyasını mı tutar? | 4 |
