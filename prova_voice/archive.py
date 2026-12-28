import json
import re
import urllib.error
import urllib.parse
import urllib.request
from collections import Counter

from .song_folder import plain_name

ADDRESS = "https://lrclib.net/api/search?"
CLOSE = 3
# Dosya adında şarkının adından olmayan ekler: (Official Video), [4K].
EXTRA = re.compile(r"\s*[(\[][^)\]]*[)\]]")


def find_lyrics(title, artist, seconds, ask=None):
    """Şarkının sözünü LRCLIB arşivinde arar; zamanlarına güvenilmediği için yalnız metni verir, yoksa None."""
    lead = re.split(r",|&|;|\bfeat\b|\bft\b", artist, flags=re.IGNORECASE)[0].strip() or artist
    hits = [hit for name in dict.fromkeys((artist, lead)) for hit in (ask or ask_archive)({"track_name": title, "artist_name": name})
            if hit.get("plainLyrics") and alike(hit["trackName"], title) and alike(hit["artistName"], lead)]
    if not hits:
        return None
    # Aynı kaydın sözü en çok kez yazılmış olanıdır; başka baskının sözü eksik ya da fazla olabilir.
    near = [hit for hit in hits if abs(hit["duration"] - seconds) <= CLOSE] or [min(hits, key=lambda hit: abs(hit["duration"] - seconds))]
    texts = [hit["plainLyrics"].strip() for hit in near]
    usual = Counter(map(plain_name, texts)).most_common(1)[0][0]
    return next(text for text in texts if plain_name(text) == usual)


def ask_archive(query):
    request = urllib.request.Request(ADDRESS + urllib.parse.urlencode(query), headers={"User-Agent": "prova-voice-engine"})
    try:
        with urllib.request.urlopen(request, timeout=20) as answer:
            return json.load(answer)
    except (urllib.error.URLError, TimeoutError, ValueError):
        raise ValueError("Söz arşivine ulaşılamadı.") from None


def alike(one, other):
    one, other = plain_name(one), plain_name(other)
    return one in other or other in one


def split_name(stem):
    """Etiketsiz dosyanın adından söyleyeni ve şarkıyı ayırır: "Söyleyen - Şarkı (Official Video)"."""
    parts = [part.strip() for part in re.split(r"\s+[-–—]\s+", EXTRA.sub("", stem.replace("_", " "))) if part.strip()]
    return (" ".join(parts[1:]), parts[0]) if len(parts) > 1 else (parts[0] if parts else stem, "")
