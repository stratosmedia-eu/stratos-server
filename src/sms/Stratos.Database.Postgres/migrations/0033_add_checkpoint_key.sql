-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PQ-04 (D-39), the same change as the SQLite provider's 0033: an audit checkpoint names the algorithm and the key
-- that signed it (alg: 'EdDSA'; kid: the key ID of the server key ring, 16 hexadecimal digits), so checkpoints stay
-- verifiable across a key change. Nothing writes checkpoints before AUD-02, so the columns are NOT NULL without a default;
-- adding them fails if the table ever holds rows.

ALTER TABLE audit_checkpoints ADD COLUMN alg text NOT NULL
    CONSTRAINT audit_checkpoints_alg_length CHECK (length(alg) BETWEEN 1 AND 50);
ALTER TABLE audit_checkpoints ADD COLUMN kid text NOT NULL
    CONSTRAINT audit_checkpoints_kid_length CHECK (length(kid) BETWEEN 1 AND 64);
