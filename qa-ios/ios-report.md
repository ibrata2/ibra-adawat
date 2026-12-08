Ran 35 tools, 5 checks did not succeed.

| Section | Tool | Files | Result | Seconds | Output / message |
|---|---|---|---|---|---|
| Files | kind of song.mp3 | song.mp3 | OK | 0 | audio |
| Files | kind of song.m4a | song.m4a | OK | 0 | audio |
| Files | kind of song.wav | song.wav | OK | 0 | audio |
| Files | kind of song.flac | song.flac | OK | 0 | audio |
| Files | kind of clip.mp4 | clip.mp4 | OK | 0 | video |
| Files | kind of vertical.mov | vertical.mov | OK | 0 | video |
| Files | kind of photo.jpg | photo.jpg | OK | 0 | image |
| Files | kind of art.webp | art.webp | OK | 0 | image |
| Files | kind of doc.pdf | doc.pdf | OK | 0 | pdf |
| Video | v.mp4 To MP4 | clip.mp4 | OK | 0.3 |  clip.mp4 (1934 KB) |
| Video | v.mov To MOV | clip.mp4 | OK | 0.1 |  clip.mov (1935 KB) |
| Video | v.m4a Extract Audio | clip.mp4 | OK | 0.0 |  clip.m4a (158 KB) |
| Video | v.1080 Compress 1080p | clip.mp4 | OK | 38.5 |  clip 1080p.mp4 (1578 KB) |
| Video | v.720 Compress 720p | clip.mp4 | OK | 2.4 |  clip 720p.mp4 (1578 KB) |
| Video | v.whatsapp WhatsApp Size | clip.mp4 | OK | 2.1 |  clip whatsapp.mp4 (1562 KB) |
| Video | v.split Cut into Parts | clip.mp4 | OK | 0.1 |  clip part 1.mp4 (591 KB), clip part 2.mp4 (1109 KB), clip part 3.mp4 (1650 KB), clip part 4.mp4 (319 KB) |
| Video | v.mute Mute | clip.mp4 | OK | 0.0 |  clip muted.mp4 (1776 KB) |
| Video | v.speech.ar Speech to Text (Arabic) | clip.mp4 | TIMEOUT | 60.1 |  |
| Video | v.speech.en Speech to Text (English) | clip.mp4 | TIMEOUT | 60.1 |  |
| Video | v.noai Remove AI Info | clip.mp4 | OK | 0.3 | No AI information was found; saved a clean copy clip clean.mp4 (1934 KB) |
| Video | v.aicheck Check for AI Info | clip.mp4 | OK | 0.1 | No AI information found |
| Audio | a.m4a To M4A | song.mp3 | OK | 0.2 |  song.m4a (230 KB) |
| Audio | a.wav To WAV | song.mp3 | OK | 0.1 |  song.wav (1726 KB) |
| Audio | a.speech.ar Speech to Text (Arabic) | speech.wav | TIMEOUT | 60.0 |  |
| Audio | a.speech.en Speech to Text (English) | speech.wav | TIMEOUT | 60.0 |  |
| Audio | a.vocals Separate the Singer's Voice | song.mp3 | OK | 13.0 | The singer's voice is ready song vocals.m4a (355 KB) |
| Audio | a.karaoke Music Without Vocals | song.mp3 | OK | 12.1 | The music without the voice is ready song music.m4a (360 KB) |
| Audio | a.noai Remove AI Info | song.mp3 | OK | 0.2 | No AI information was found; saved a clean copy song clean.m4a (230 KB) |
| Audio | a.aicheck Check for AI Info | song.mp3 | OK | 0.0 | No AI information found |
| Image | i.jpg To JPG | photo.jpg | OK | 0.1 |  photo.jpg (143 KB) |
| Image | i.png To PNG | photo.jpg | OK | 0.1 |  photo.png (387 KB) |
| Image | i.heic To HEIC | photo.jpg | OK | 0.2 |  photo.heic (105 KB) |
| Image | i.pdf To PDF | photo.jpg + person.png | OK | 0.1 |  photo.pdf (443 KB) |
| Image | i.compress Compress | photo.jpg | OK | 0.0 |  photo small.jpg (112 KB) |
| Image | i.nobg Remove Background | person.png | FAIL | 1.3 | No subject was found in this picture |
| Image | i.story Story 9:16 | photo.jpg | OK | 0.7 |  photo story.jpg (155 KB) |
| Image | i.post Post 4:5 | photo.jpg | OK | 0.4 |  photo post.jpg (124 KB) |
| Image | i.square Square 1:1 | photo.jpg | OK | 0.3 |  photo square.jpg (112 KB) |
| Image | i.ocr Copy Text | photo.jpg | OK | 1.7 |  photo text.txt (0 KB) |
| Image | i.noai Remove AI Info | photo.jpg | OK | 0.1 | No AI information was found; saved a clean copy photo clean.jpg (143 KB) |
| Image | i.aicheck Check for AI Info | photo.jpg | OK | 0.0 | No AI information found |
| PDF | p.merge Merge PDFs | doc.pdf + doc2.pdf | OK | 0.0 |  doc merged.pdf (6 KB) |
| PDF | p.png Pages to PNG | doc.pdf | OK | 0.0 |  doc page 1.png (47 KB), doc page 2.png (48 KB) |
| PDF | p.txt To Text | doc.pdf | OK | 0.0 |  doc.txt (0 KB) |