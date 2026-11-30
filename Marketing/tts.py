import asyncio, json, os, sys
import edge_tts

ROOT = os.path.dirname(os.path.abspath(__file__))
TEXT = open(os.path.join(ROOT, "narration.txt"), encoding="utf-8").read()

VOICE = "en-US-AndrewNeural"
RATE = os.environ.get("TTS_RATE", "-8%")
PITCH = os.environ.get("TTS_PITCH", "-8Hz")

OUT = os.path.join(ROOT, "audio")
os.makedirs(OUT, exist_ok=True)
MP3 = os.path.join(OUT, "narration.mp3")
WORDS = os.path.join(OUT, "words.json")


async def main():
    comm = edge_tts.Communicate(TEXT, VOICE, rate=RATE, pitch=PITCH, boundary="WordBoundary")
    words = []
    with open(MP3, "wb") as f:
        async for chunk in comm.stream():
            if chunk["type"] == "audio":
                f.write(chunk["data"])
            elif chunk["type"] == "WordBoundary":
                words.append({
                    "text": chunk["text"],
                    "start": round(chunk["offset"] / 10_000_000, 4),
                    "duration": round(chunk["duration"] / 10_000_000, 4),
                })
    with open(WORDS, "w", encoding="utf-8") as f:
        json.dump(words, f, indent=1)
    print("words:", len(words))
    print("last word ends at:", words[-1]["start"] + words[-1]["duration"] if words else 0)


asyncio.run(main())
