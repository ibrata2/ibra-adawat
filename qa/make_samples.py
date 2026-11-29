"""Makes the sample files the QA runs use: a song (voice over music) in several formats, a video with sound, speech,
pictures, a PDF, subtitles and a few documents. Needs ffmpeg and espeak-ng. Usage: python3 make_samples.py <folder>"""
import os, subprocess, sys, zipfile

out = sys.argv[1] if len(sys.argv) > 1 else "samples"
os.makedirs(out, exist_ok=True)
p = lambda name: os.path.join(out, name)


def ff(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-y", *args], check=True)


# Speech (English, so every platform's recognizer can read it) and a "song": the voice over a chord.
subprocess.run(["espeak-ng", "-s", "150", "-w", p("voice.wav"),
                "Hello, this is a test of the converter. The music plays behind the voice, and the voice should come out clean."], check=True)
ff("-i", p("voice.wav"), "-f", "lavfi", "-i", "sine=f=220:d=12", "-f", "lavfi", "-i", "sine=f=277:d=12", "-f", "lavfi", "-i", "sine=f=330:d=12",
   "-filter_complex", "[0]adelay=1000|1000,apad[v];[1][2][3]amix=3,volume=0.6[m];[v][m]amix=2:duration=shortest:normalize=0,aformat=channel_layouts=stereo",
   "-t", "10", "-ar", "44100", p("song.wav"))
ff("-i", p("song.wav"), "-b:a", "192k", p("song.mp3"))
ff("-i", p("song.wav"), "-c:a", "aac", "-b:a", "192k", p("song.m4a"))
ff("-i", p("song.wav"), p("song.flac"))
ff("-i", p("voice.wav"), "-ar", "16000", "-ac", "1", p("speech.wav"))

# A video with that sound, and a second one for joining.
ff("-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=10", "-i", p("song.wav"), "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "28",
   "-c:a", "aac", "-shortest", "-movflags", "+faststart", p("clip.mp4"))
ff("-f", "lavfi", "-i", "smptebars=s=1280x720:r=30:d=4", "-f", "lavfi", "-i", "sine=f=440:d=4", "-c:v", "libx264", "-pix_fmt", "yuv420p",
   "-c:a", "aac", "-shortest", p("clip2.mp4"))
ff("-f", "lavfi", "-i", "testsrc2=s=1080x1920:r=30:d=5", "-f", "lavfi", "-i", "sine=f=330:d=5", "-c:v", "libx264", "-pix_fmt", "yuv420p",
   "-c:a", "aac", "-shortest", p("vertical.mov"))

# A small "band" for Change Instruments: a melody with harmonics (like a keyboard), a bass line, kick-and-hat beats and the voice.
ff("-f", "lavfi", "-i", "aevalsrc='0.25*sin(2*PI*t*(261.63*(lt(mod(t,4),1))+329.63*(gte(mod(t,4),1)*lt(mod(t,4),2))+392*(gte(mod(t,4),2)*lt(mod(t,4),3))+523.25*gte(mod(t,4),3)))*exp(-2*mod(t,1))"
   "+0.12*sin(4*PI*t*(261.63*(lt(mod(t,4),1))+329.63*(gte(mod(t,4),1)*lt(mod(t,4),2))+392*(gte(mod(t,4),2)*lt(mod(t,4),3))+523.25*gte(mod(t,4),3)))*exp(-3*mod(t,1))"
   "+0.3*sin(2*PI*t*(65.41*lt(mod(t,2),1)+98*gte(mod(t,2),1)))"
   "+0.5*sin(2*PI*55*t)*exp(-25*mod(t,0.5))':s=44100:d=12", "-ac", "2", p("band-music.wav"))
ff("-i", p("band-music.wav"), "-i", p("voice.wav"), "-filter_complex", "[1]adelay=1500|1500,apad,aformat=channel_layouts=stereo:sample_rates=44100[v];[0][v]amix=2:duration=first:normalize=0",
   p("band.wav"))
os.remove(p("band-music.wav"))

# Pictures: a photo, a PNG with a person-like shape on a plain background, a WebP.
ff("-f", "lavfi", "-i", "testsrc2=s=1600x1067", "-frames:v", "1", "-q:v", "3", p("photo.jpg"))
ff("-f", "lavfi", "-i", "color=c=0xdddddd:s=800x800", "-vf", "drawbox=x=300:y=150:w=200:h=200:color=0x8a5a3c:t=fill,drawbox=x=250:y=350:w=300:h=450:color=0x2244aa:t=fill",
   "-frames:v", "1", p("person.png"))
ff("-f", "lavfi", "-i", "mandelbrot=s=1024x768", "-frames:v", "1", p("art.webp"))

# Subtitles for burning in.
with open(p("clip.srt"), "w", encoding="utf-8") as f:
    f.write("1\n00:00:01,000 --> 00:00:04,000\nHello, this is a test\n\n2\n00:00:04,500 --> 00:00:08,000\nمرحبا هذا اختبار\n")


# A two-page PDF with text, written by hand so no library is needed.
def pdf(path, pages):
    objects = ["<< /Type /Catalog /Pages 2 0 R >>", None, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"]
    kids = []
    for text in pages:
        stream = f"BT /F1 28 Tf 72 700 Td ({text}) Tj ET"
        objects.append(f"<< /Length {len(stream)} >>\nstream\n{stream}\nendstream")
        content = len(objects)
        objects.append(f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents {content} 0 R /Resources << /Font << /F1 3 0 R >> >> >>")
        kids.append(f"{len(objects)} 0 R")
    objects[1] = f"<< /Type /Pages /Kids [{' '.join(kids)}] /Count {len(kids)} >>"
    body, offsets = b"%PDF-1.4\n", []
    for i, obj in enumerate(objects, 1):
        offsets.append(len(body))
        body += f"{i} 0 obj\n{obj}\nendobj\n".encode()
    xref = len(body)
    body += f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode()
    body += "".join(f"{o:010d} 00000 n \n" for o in offsets).encode()
    body += f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode()
    open(path, "wb").write(body)


pdf(p("doc.pdf"), ["IBMC test page one", "IBMC test page two"])
pdf(p("doc2.pdf"), ["Second PDF"])

# Documents and an archive.
with open(p("notes.md"), "w", encoding="utf-8") as f:
    f.write("# IBMC\n\nA **test** document with a list:\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |\n")
with open(p("table.csv"), "w", encoding="utf-8") as f:
    f.write("name,count\napples,3\npears,5\n")
with open(p("text.txt"), "w", encoding="utf-8") as f:
    f.write("Plain text for IBMC.\nسطر عربي.\n")
with zipfile.ZipFile(p("bundle.zip"), "w") as z:
    z.write(p("text.txt"), "text.txt")
    z.write(p("notes.md"), "notes.md")

for name in sorted(os.listdir(out)):
    print(f"{name:16} {os.path.getsize(p(name)):>9}")
