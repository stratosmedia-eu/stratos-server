# Music test fixtures

`silence.{mp3,flac,m4a,ogg,opus}`: 0.3 seconds of silence, no tags. Tests copy one and write the tags they need into
the copy with TagLib# (`TaggedFile`). Made with FFmpeg 6.1:

```sh
for f in "mp3:-c:a libmp3lame -b:a 32k" "flac:-c:a flac" "m4a:-c:a aac -b:a 32k" "ogg:-c:a libvorbis -q:a 0" "opus:-c:a libopus -b:a 16k"; do
  ext=${f%%:*}; ffmpeg -v error -y -f lavfi -i anullsrc=r=22050:cl=mono -t 0.3 -map_metadata -1 ${f#*:} silence.$ext
done
```
