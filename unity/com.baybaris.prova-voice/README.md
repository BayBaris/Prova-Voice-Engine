# Prova Voice (Unity)

[Prova Voice Engine](https://github.com/BayBaris/Prova-Voice-Engine)'in hazırladığı şarkıyı Unity'de okur ve çalar. Paketin içinde yapay zekâ yoktur; yalnız `map.json` ile `audio.ogg` dosyalarını kullanır.

## Kurmak

Package Manager'da "Install package from git URL" seçilir:

```text
https://github.com/BayBaris/Prova-Voice-Engine.git?path=/unity/com.baybaris.prova-voice
```

Unity 6 ve üstü gerekir.

## Kullanmak

| Sınıf | Ne yapar |
|---|---|
| `SongMap` | Haritayı okur: vuruşlar, satırlar, kelimeler, heceler. Sözsüz şarkıda sözün yerine `notes`, `charts`, `sections`, `leads` ve `bars` doludur. `Syllable.Length` hecenin süresidir, `Write` düzeltilen haritayı metne çevirir |
| `SongFolder` | Diskteki şarkı klasörlerini listeler, sesi açar |
| `SongClock` | Şarkıyı çalar, `Now` ile o an kulağa gelen saniyeyi verir. `volume` ses düzeyi, `lag` oyuncunun gecikmesidir |

```csharp
var song = SongFolder.List(songsPath)[0];
clock.Play(await song.LoadSound());

// Her karede: şu an hangi hece söyleniyor?
var now = clock.Now;
var syllable = song.Map.lines.SelectMany(line => line.words).SelectMany(word => word.syllables)
    .LastOrDefault(each => each.start <= now);
```

Oyunda bir hecenin zamanı `Time.time` ile değil `SongClock.Now` ile karşılaştırılır; kare atlansa da ses ve oyun ayrılmaz.

Harita oyunun içine `TextAsset` olarak konduysa `SongMap.Read(asset.text)` yeter.

## Denemek

`unity/Demo` küçük bir Unity projesidir. Motorun `songs/` klasöründeki şarkıları kendisi bulur.
