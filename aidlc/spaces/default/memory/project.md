# Project Rules

Open E-Scooter Sharing Core. Kodlama kurallarının tamamı kökteki `CLAUDE.md`'dedir ve her aşamada geçerlidir.
Bir AI-DLC varsayılanı `CLAUDE.md` ile çatışırsa `CLAUDE.md` kazanır.

## Way of Working

- **Integration branch**: dev
- **Changes reach main**: by pull request
- Dallar `dev`'den açılır, PR'lar `dev`'e gider. `prod` yalnızca `dev`'den sürüm birleşmesi alır.
- Bir adım = bir PR (bir Unit ya da Bolt bir PR'dır). Adım bitince dur ve özetle: ne yapıldı / neden / hangi dosyalara bakmalı / yetkinlik.
- Her adımın başında dokunulacak kod proje sahibiyle uçtan uca incelenir. Yeni bir teknoloji ilk geldiğinde önce neden ve nasıl çalıştığı anlatılır.
- Sorular ve AI-DLC dokümanları Türkçe; kod, kod yorumları ve commit mesajları İngilizce.

## Kaynaklar

- Tasarımın tek doğruluk kaynağı `OESC/design/` (01 → 05). Tersine mühendislik ve gereksinim aşamaları önce oradan okur, var olan bilgiyi yeniden üretmez.
- `aidlc/` bir işin çalışma kaydıdır (durum, sorular, onaylar, ara dokümanlar). Kalıcı her karar ve gereksinim aynı PR'da `OESC/design/`'a işlenir (mimari karar: 04 §7'ye ADR; yol haritası: 05 §4). Çatışmada `OESC/design/` kazanır.
- Arayüz işleri beklemededir; odak backend, altyapı ve sistem.

## Testing Posture

- **Methodology**: test-after, adımla aynı PR'da. Ayrıntılı test kuralları `CLAUDE.md` "Test" bölümündedir.
- Bir adım bitmeden önce: `dotnet build` uyarısız, ilgili testler ve mimari testler yeşil. ADR-020 testleri silinmez, atlanmaz, zayıflatılmaz.

## Deployment

- Henüz bir dağıtım hedefi yoktur; hiçbir aşama dağıtım yapmaz.

## Code Style

- `CLAUDE.md` "C# stili", `.editorconfig` ve `Directory.Build.props`.
