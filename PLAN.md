# Plan

Amaç: Prova'daki gibi hece hece oynanan ritim oyunlarına, Unity'de ve başka motorlarda, Türkçe ve İngilizce şarkı hazırlamak.

- **1.4 İngilizce heceleme:** kural tek ses olan harf çiftlerini bölüyor (`somet|hing`, `not|her`); zaman doğru, ekrandaki yazı yanlış.
- **1.5 Basılı tutma:** oyun, hecenin başı ile bitişinin arasından tutma süresini çıkarır; bunun için bitişler sesin söndüğü ana oturmalı. Uzayan son hecelerde ve "oh" gibi nidalarda bitiş erken kalıyor. Hangi uzunluğun tutma sayılacağına oyun karar verir.
- **1.7 Sözsüz ekleme:** söz de verilmeden, yalnız ses dosyasıyla şarkı eklemek. Karar bekliyor: söz bir arşivden mi aranacak, sesten mi yazıya dökülecek.
- **2.2 Kelimeyi tek tek taşımak:** söz eşitleme ekranı satırı bütün hâlinde kaydırıyor. Satırın başı doğruyken içindeki bir kelime yarım saniye kayabiliyor; söz sayfasındaki ses çiziminde kelimenin çizgisi tutulup taşınabilmeli.
- **3.1 Unity okuyucusu:** harita ve ses için küçük paket, örnek sahne. Editör açık olur, oyun içinde denenir. Prova'nın Unity denemesinde yazılacak C# okuyucu temel alınır; örnek sahnenin Prova olup olmayacağı karar bekliyor.
- **3.2 Davul ve melodi:** sözsüz şarkılar için ek katmanlar.
- **3.3 Kendin ekle:** önce şarkıları geliştirici ekler, oyuncunun kendi şarkısını eklediği bölüm sonra gelir. Motor oyuna girmez, ek paket olarak da indirilmez; oyun küçük kalır ve oyuncunun ekran kartında hesap yapmaz. Karar bekliyor: oyuncu heceleri şarkıyı çalarken kendi basarak mı işaretleyecek, bu araçla hazırlanmış şarkıyı mı yükleyecek.

Satılacak oyunda şarkıların kullanım izni gerekir. Demucs'un kodu MIT, ağırlıklarının lisansı README'sinde belirtilmemiş; ayırma adımı bu yüzden değiştirilebilir kurulur.
