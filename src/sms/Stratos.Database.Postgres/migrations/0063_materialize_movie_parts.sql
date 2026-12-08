-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CAPI-30. Give each numbered movie part a file item with the same UUID as the scan entry.
-- This lets the existing probe and playback paths use that file's own duration and streams.
-- The scan entry still owns the file's lifetime and the film still owns progress.

INSERT INTO media_items (id, library_id, parent_id, root_id, kind, title, sort_title, year, path, index_number, external_ids, date_added, date_modified)
SELECT part.id, film.library_id, film.id, part.root_id, 'moviePart', film.title, film.sort_title,
       film.year, part.path, part.part_number, '{}', film.date_added, film.date_modified
FROM media_item_parts AS part JOIN media_items AS film ON film.id = part.media_item_id
WHERE film.kind = 'movie' AND part.part_number IS NOT NULL AND part.version_name IS NULL
ON CONFLICT DO NOTHING;

INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts)
SELECT part.id, part.size_bytes, part.modified_at, part.missing_since, 'probing', 0
FROM media_item_parts AS part JOIN media_items AS file ON file.id = part.id
WHERE file.kind = 'moviePart' AND file.parent_id = part.media_item_id
ON CONFLICT (media_item_id) DO NOTHING;

CREATE FUNCTION sync_movie_part_playback() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
    IF TG_OP = 'DELETE' THEN
        DELETE FROM media_items WHERE id = OLD.id AND kind = 'moviePart';
        RETURN OLD;
    END IF;

    IF TG_OP = 'INSERT' THEN
        IF NEW.part_number IS NOT NULL AND NEW.version_name IS NULL THEN
            INSERT INTO media_items (id, library_id, parent_id, root_id, kind, title, sort_title, year, path, index_number, external_ids, date_added, date_modified)
            SELECT NEW.id, film.library_id, film.id, NEW.root_id, 'moviePart', film.title, film.sort_title,
                   film.year, NEW.path, NEW.part_number, '{}', film.date_added, film.date_modified
            FROM media_items AS film
            WHERE film.kind = 'movie' AND film.id = NEW.media_item_id
            ON CONFLICT DO NOTHING;
            INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts)
            SELECT NEW.id, NEW.size_bytes, NEW.modified_at, NEW.missing_since, 'probing', 0
            FROM media_items AS file
            WHERE file.id = NEW.id AND file.kind = 'moviePart' AND file.parent_id = NEW.media_item_id
            ON CONFLICT (media_item_id) DO NOTHING;
        END IF;
    ELSE
        UPDATE media_item_files
        SET size_bytes = NEW.size_bytes,
            modified_at = NEW.modified_at,
            missing_since = NEW.missing_since,
            next_stage = CASE WHEN NEW.size_bytes IS DISTINCT FROM OLD.size_bytes OR NEW.modified_at IS DISTINCT FROM OLD.modified_at THEN 'probing' ELSE next_stage END,
            stage_attempts = CASE WHEN NEW.size_bytes IS DISTINCT FROM OLD.size_bytes OR NEW.modified_at IS DISTINCT FROM OLD.modified_at THEN 0 ELSE stage_attempts END,
            stage_error = CASE WHEN NEW.size_bytes IS DISTINCT FROM OLD.size_bytes OR NEW.modified_at IS DISTINCT FROM OLD.modified_at THEN NULL ELSE stage_error END,
            stage_retry_at = CASE WHEN NEW.size_bytes IS DISTINCT FROM OLD.size_bytes OR NEW.modified_at IS DISTINCT FROM OLD.modified_at THEN NULL ELSE stage_retry_at END
        WHERE media_item_id IN (SELECT id FROM media_items WHERE id = NEW.id AND kind = 'moviePart');
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER movie_part_playback_sync
AFTER INSERT OR UPDATE OF size_bytes, modified_at, missing_since OR DELETE ON media_item_parts
FOR EACH ROW EXECUTE FUNCTION sync_movie_part_playback();
