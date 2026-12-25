# Plan

Amaç: Prova'daki gibi hece hece oynanan ritim oyunlarına, Unity'de ve başka motorlarda, Türkçe ve İngilizce şarkı hazırlamak.

- **1.3 Türkçe:** Türkçe harf modeli ve heceleme kuralı. Aday modeller konuşmayla eğitilmiş, sapma gerçek bir şarkıda ölçülür: `m3hrdadfi/wav2vec2-large-xlsr-turkish` (Apache 2.0), `mpoyraz/wav2vec2-xls-r-300m-cv7-turkish` (CC BY 4.0).
- **1.4 İngilizce heceleme:** kural tek ses olan harf çiftlerini bölüyor (`somet|hing`, `not|her`); zaman doğru, ekrandaki yazı yanlış.
- **2.1 Dinleyip düzeltme ekranı:** güveni düşük kelimeler, elle düzeltme. Önce maket.
- **3.1 Unity okuyucusu:** harita ve ses için küçük paket, örnek sahne. Editör açık olur, oyun içinde denenir. Prova'nın Unity denemesinde yazılacak C# okuyucu temel alınır; örnek sahnenin Prova olup olmayacağı karar bekliyor.
- **3.2 Davul ve melodi:** sözsüz şarkılar için ek katmanlar.

Satılacak oyunda şarkıların kullanım izni gerekir. Demucs'un kodu MIT, ağırlıklarının lisansı README'sinde belirtilmemiş; ayırma adımı bu yüzden değiştirilebilir kurulur.
