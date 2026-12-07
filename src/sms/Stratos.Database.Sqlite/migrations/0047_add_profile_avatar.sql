-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.

-- The profile's avatar (PROF-09): the identifier of a built-in picture (AvatarCatalog), or NULL before one is stored.
-- A profile without one shows the default that AvatarCatalog.DefaultFor derives from its ID, and the next write stores it.
ALTER TABLE profiles ADD COLUMN avatar_id TEXT NULL
    CONSTRAINT profiles_avatar_id_not_empty CHECK (avatar_id <> '');
