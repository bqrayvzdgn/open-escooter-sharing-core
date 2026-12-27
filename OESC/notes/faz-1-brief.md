# Faz 1 — AI-DLC başlangıç girdisi

AI-DLC'ye verilecek iş tanımı. Onaylanmış bir tasarım değildir; gereksinim aşamasında netleşir.
Kapsam, MVP sonrası faz planındaki Faz 1'in özetinden ve [05 §4](../design/05-reconciliation.md)'ten derlendi.

Başlatmak için, repoda açılmış bir Claude Code oturumunda:

```
/aidlc classic OESC/notes/faz-1-brief.md dosyasındaki Faz 1
```

## Amaç

1. **Borç ödeme yolu.** Tahsilatı başarısız olan sürücü bugün yeni kiralama yapamıyor (FR-PY-06), ama borcunu ödeyebileceği bir yol yok.
2. **Sistemi ölçülebilir yapmak.** İzleme altyapısı (05 §4, iş 2: OTel Collector, Prometheus, Tempo, Grafana).
3. **Park hâlindeki aracın bataryası Filo'ya ulaşmıyor** (FR-FL-05). `Device.ShouldPublish` batarya değişimine bakmıyor: kilitli ve yerinden oynamayan bir aracın bataryası eşiğin altına düşse de Filo eski değeri görür, araç kiralanabilir görünebilir. Kod okunarak bulundu, henüz testle gösterilmedi.

## Gereksinim aşamasında netleşecekler

- Faz sırası henüz proje sahibince onaylanmadı.
- Sanal scooter'ın fiziksel kontrolleri Faz 3'te mi kalacak, Faz 1'e mi çekilecek.
- Faz 1'e outbox sinyali ve gecikme metriği (05 §4, iş 1) dahil mi.

## Sınırlar

Arayüz işi yok. Yeni her teknoloji ilk geldiği adımda anlatılarak eklenir.
