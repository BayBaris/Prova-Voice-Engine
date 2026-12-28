# Prova Voice Maker (Unity)

[Prova Voice Engine](https://github.com/BayBaris/Prova-Voice-Engine)'in oyunun içinde çalışan hâli: oyuncunun verdiği şarkıyı ve sözlerini hece hece haritaya çevirir. Python kurulmaz, ses bilgisayardan çıkmaz.

Hazırlanmış şarkıları yalnız çalacak oyuna bu paket gerekmez; onun için `com.baybaris.prova-voice` yeter.

## Kullanmak

```csharp
using var models = new OnnxModels(modelFolder);
var maker = new SongMaker(models);
var song = await Task.Run(() => maker.Make(left, right, clip.frequency, lyrics, Language.Of(lyrics), (step, part) => Show(step, part), cancel));
File.WriteAllText(path, song.ToJson(id, title, artist));
```

`Make` uzun sürer, ana iş parçacığında çağrılmaz. Yazdığı `map.json`'ı `SongMap` okur. `Doubtful` satırlar net duyulmamıştır, oyuncuya dinletilir.

## Modeller

`OnnxModels` klasörde dört dosya arar: `vocals.onnx`, `drums.onnx`, `tr.onnx`, `en.onnx`. Ekran kartı DirectML ile kullanılır, bu yüzden markası fark etmez; kart yoksa işlemci çalışır, birkaç dakika sürer. Yanında ONNX Runtime 1.24 DirectML dosyaları bulunmalıdır. Modeller ve bu dosyalar büyük olduğu için depoda durmaz.

Ses ayırma modelinin (Demucs) ağırlık lisansı belirtilmemiştir; oyunla dağıtmadan önce netleştirilmelidir. Türkçe harf modeli (`mpoyraz/wav2vec2-xls-r-300m-cv7-turkish`) CC BY 4.0'dır, adı anılır.
