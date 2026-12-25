# Plan

Amaç: Prova'daki gibi hece hece oynanan ritim oyunlarına, Unity'de ve başka motorlarda, Türkçe ve İngilizce şarkı hazırlamak.

- **1.4 İngilizce heceleme:** kural tek ses olan harf çiftlerini bölüyor (`somet|hing`, `not|her`); zaman doğru, ekrandaki yazı yanlış.
- **1.5 Basılı tutma:** oyun, hecenin başı ile bitişinin arasından tutma süresini çıkarır; bunun için bitişler sesin söndüğü ana oturmalı. Uzayan son hecelerde ve "oh" gibi nidalarda bitiş erken kalıyor. Hangi uzunluğun tutma sayılacağına oyun karar verir.
- **1.7 Sözsüz ekleme:** söz de verilmeden, yalnız ses dosyasıyla şarkı eklemek. Karar bekliyor: söz bir arşivden mi aranacak, sesten mi yazıya dökülecek.
- **2.1 Dinleyip düzeltme ekranı:** güveni düşük kelimeler, elle düzeltme. Önce maket.
- **3.1 Unity okuyucusu:** harita ve ses için küçük paket, örnek sahne. Editör açık olur, oyun içinde denenir. Prova'nın Unity denemesinde yazılacak C# okuyucu temel alınır; örnek sahnenin Prova olup olmayacağı karar bekliyor.
- **3.2 Davul ve melodi:** sözsüz şarkılar için ek katmanlar.
- **3.3 Motorun oyundaki yeri:** şarkıyı yalnız geliştirici mi ekleyecek, oyuncu da mı. Oyuncu ekleyecekse motorun kurulumu (4,5 GB) küçülmeli ya da iş bir sunucuda yapılmalı.

Satılacak oyunda şarkıların kullanım izni gerekir. Demucs'un kodu MIT, ağırlıklarının lisansı README'sinde belirtilmemiş; ayırma adımı bu yüzden değiştirilebilir kurulur.
