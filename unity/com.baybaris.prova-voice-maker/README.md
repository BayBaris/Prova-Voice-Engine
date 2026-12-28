# Prova Voice Maker (Unity)

[Prova Voice Engine](https://github.com/BayBaris/Prova-Voice-Engine)'in oyunun içinde çalışan hâli: oyuncunun verdiği şarkıyı ve sözlerini hece hece, sözü yoksa nota nota haritaya çevirir. Python kurulmaz, ses bilgisayardan çıkmaz.

Hazırlanmış şarkıları yalnız çalacak oyuna bu paket gerekmez; onun için `com.baybaris.prova-voice` yeter.

## Kullanmak

```csharp
using var models = new OnnxModels(modelFolder);
var maker = new SongMaker(models);
var song = await Task.Run(() => maker.Make(left, right, clip.frequency, lyrics, Language.Of(lyrics), (step, part) => Show(step, part), cancel));
File.WriteAllText(path, song.ToJson(id, title, artist));
```

`Make` uzun sürer, ana iş parçacığında çağrılmaz. Yazdığı `map.json`'ı `SongMap` okur. `Doubtful` satırlar net duyulmamıştır, oyuncuya dinletilir.

Sözü olmayan şarkı `MakeWordless` ile hazırlanır; söz ve dil istemez, haritaya notaları ve üç zorluğun basışlarını yazar. Basılacak nota duyulmazsa `FormatException` verir.

## Modeller

Modeller (`vocals.onnx`, `drums.onnx`, `tr.onnx`, `en.onnx`; sözsüz şarkı için `bass.onnx` ve `pitches.onnx`) ile Windows kitaplıkları (`onnxruntime.dll`, `DirectML.dll`) büyük olduğu için depoda durmaz. Motorun klasöründe bir kez hazırlanır:

```powershell
uv run --extra models prova-voice models
```

Komut modelleri deneme projesinin `StreamingAssets/ProvaVoice` klasörüne, kitaplıkları bu paketin `Plugins/x86_64` klasörüne yazar. Başka projede `--to` ile yer verilir.

Ekran kartı DirectML ile kullanılır, bu yüzden markası fark etmez. Kart yoksa işlemci çalışır, birkaç dakika sürer; dört dakikalık sözsüz bir şarkı denendiği bilgisayarda kartla 1, kartsız 7 dakikada hazırlandı ve kartsızken 6 GB'a yakın bellek kullandı. Yalnız 64 bit Windows desteklenir.

Ses ayırma modelinin (Demucs) ağırlık lisansı belirtilmemiştir; oyunla dağıtmadan önce netleştirilmelidir. Türkçe harf modeli (`mpoyraz/wav2vec2-xls-r-300m-cv7-turkish`) CC BY 4.0'dır, adı anılır.
