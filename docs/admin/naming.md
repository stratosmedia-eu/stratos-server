<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# File and folder naming guide

Stratos reads your media library directly from your storage disks. To match artwork, metadata, and episode orders accurately, organize your folders and files following the patterns below.

Every example in this guide is taken directly from the test suite of Stratos Media Server.

---

## 1. Movies

Movies can be placed in individual folders or as standalone files in your movie library root.

### Standard movie layouts

When a movie has its own folder, the folder name sets the title and release year.

```text
Movie (2010)/Movie (2010).mkv
The Wolf of Wall Street (2013)/The Wolf of Wall Street (2013).mkv
St. Vincent (2014)/St. Vincent (2014).mp4
Movie (2010)/movie.mkv
Movie (2010).mkv
Movie.mkv
```

### Quality and release tags

Release tags, codecs, and resolutions in the file name are cleaned automatically:

```text
Arrival/Arrival.2016.2160p.Blu-Ray.HEVC.mkv
Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - JEFF/Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - JEFF.mp4
```

### External database IDs

Add TMDb or IMDb IDs in curly braces or square brackets to guarantee an exact match:

```text
The Matrix (1999) {tmdb-603}/The Matrix (1999).mkv
The Matrix (1999) {imdb-tt0133093}/The Matrix (1999) {imdb-tt0133093}.mkv
The Matrix (1999) [tmdbid-603]/matrix.mkv
The Matrix {tmdb-603}.mkv
Tagged Movie/Tagged Movie {tmdb-5}.mkv
```

### Multi-part movies

Movies split across multiple files are detected and ordered using `part`, `cd`, or `disc` indicators:

```text
Bad Boys (2006)/Bad Boys (2006) part1.mkv
Bad Boys (2006)/Bad Boys (2006) part2.mkv
Bad Boys (2006)/Bad Boys (2006) cd2.avi
Bad Boys {tmdb-9} part3.mkv
Musicals/The Sound of Music (1965) (Disc 02)
```

### Editions and versions

Different cuts of the same movie can be distinguished by edition tags or version names:

```text
Title (2010)/Title (2010) - Director's Cut.mkv
Title (2010)/Title (2010) {edition-Theatrical}.mkv
Title (2010)/Title (2010) {tmdb-7} {edition-Extended}.mkv
Title (2010)/Title (2010) - 1080p.mkv
Title (2010)/Title (2010) [hsbs].mkv
The Phantom of the Opera (1925)/The Phantom of the Opera (1925) - 1929 version.mkv
Title (2010)/Title (2010) - Director's Cut part2.mkv
```

### Trailers and extras

Trailers and bonus videos inside a movie folder are recognized as extras rather than separate movies:

```text
Movie (2010)/trailer.mkv
Movie (2010)/Movie (2010)-trailer.mkv
```

---

## 2. TV Shows

TV libraries are structured by series, season, and episode.

### Standard series and season layouts

The series folder defines the show name. Each season gets its own folder:

```text
Show (2019)/Season 4/Show (2019).S04E03.mkv
The Simpsons/Season 25/The Simpsons.S25E09.Steal this episode.mp4
1883 (2021)/Season 1/1883 S01E01.mkv
Show/Season 01/S01E02 - Title.mkv
Show/Staffel 3/Show S03E10.mkv
Show/S01E02.mkv
```

Alternate numbering formats like `1x02` or `02x03` are supported:

```text
Show/Season 1/Show - 1x02.mkv
Show/Season 2/Show - 02x03-04.mkv
```

### Multi-episode files

Files that contain two or more episodes combined:

```text
Show/Season 1/Show - S01E01-E02.mkv
Show/Season 1/Show S01E01E02E03.mkv
```

### Number-only files inside season folders

If a file only has an episode number, the season is taken from the containing season folder:

```text
Show/Season 3/05 - Title.mkv
Show/Season 2/Episode 16.avi
Example Hero (2015)/Season 1/Example-Hero.Man.01.1080p.GroupRG.[AB12CD].mkv
```

### Specials and extras (Season 0)

Specials, interviews, recaps, and bonus content belong in `Specials`, `Season 0`, or `Extras` folders, or use `S00` in the file name:

```text
Show/Specials/Show - S00E01.mkv
Show/Specials/02 - Recap.mkv
Show/Season 0/03 - Behind the Scenes.mkv
Show/Season 00/Show - S00E04.mkv
Show/Extras/S00E05.mkv
```

### Absolute episode numbering (Anime)

Anime and continuous daily shows without seasons use absolute episode numbers:

```text
Anime Show/[Group] Anime Show - 05 [1080p].mkv
Case Closed (1996-2007)/Case Closed - 317.mkv
The Simpsons/The Simpsons 889.avi
```

---

## 3. Music

Music libraries are organized by artist and album, or flat album folders.

### Standard album layouts

```text
ABBA/Arrival (1976)/01.flac
Unknown Band - Demo Tape (2001)/03.ogg
1999 - Album/01.mp3
Music/Artist/[2004] Album/01.mp3
```

### Multi-disc albums

Multi-disc albums place discs in numbered subfolders:

```text
Pink Floyd/The Wall/CD2/01.flac
Pink Floyd/The Wall/Disc 1/01.flac
```

### Track file names

Track numbers and titles can be formatted in common numbering styles:

```text
01 - Dancing Queen.flac
02. Money.mp3
1-03 Hey You.flac
07 Song_Name.ogg
Intro.mp3
```

Supported music audio formats include `.flac`, `.opus`, `.mp3`, and `.ogg`.

---

## 4. Audiobooks

Audiobook libraries organize spoken word titles by author, series, and book.

### Standard book layouts

```text
Dune
Frank Herbert - Dune
Frank Herbert/Dune
1984
```

### Series and numbered book layouts

Series folders group related titles. Decimal positions are supported for novellas or interludes:

```text
Frank Herbert/Dune Chronicles/1 - Dune
Terry Pratchett/Discworld/Book 2.5 - Interlude
Author/Series/Title Without Number
```

### Multi-disc and multi-part audiobooks

Books split into multiple discs or parts use dedicated subfolders:

```text
Book/CD 1/1.mp3
Book/CD 2/1.mp3
Book/CD 10/1.mp3
```

Supported audiobook formats include `.m4b`, `.mp3`, `.m4a`, `.ogg`, `.flac`, and `.opus`.

---

## 5. Comic Books and Manga

Comic libraries hold graphic novels, ongoing series, and manga volumes in digital archive formats.

### Series and issue files

```text
Saga/Saga 054 (2018) (Digital).cbz
Saga/Saga #12.cbr
Lone Wolf/Lone Wolf and Cub (1987).cbt
```

### Manga and volume numbering

```text
One Piece/One Piece v03.cb7
One Piece/One Piece Vol. 101 (2022).cbz
```

### Standalone graphic novels

Single issues or graphic novels can sit directly in the library root:

```text
Watchmen.cbz
```

Supported comic archive formats include `.cbz`, `.cbr`, `.cb7`, and `.cbt`.

---

## 6. Ebooks

Ebook libraries organize digital books and documents.

### Standard book layouts

Books can be organized in author folders or placed in the library root:

```text
Pratchett/The Colour of Magic.epub
Andrić/Na Drini ćuprija.PDF
```

Underscores in file names are automatically replaced with clean spaces:

```text
Pratchett/The_Colour_of_Magic.epub
```

Supported ebook formats include `.epub` and `.pdf`. Ancillary files like `.calibre` folders, `notes.txt`, or `.mobi` files are ignored by the scanner.
