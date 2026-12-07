CREATE TABLE IF NOT EXISTS verified_review_decisions (
    id                bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    repo              text        NOT NULL,
    pr_number         int         NOT NULL CHECK (pr_number > 0),
    source            text        NOT NULL CHECK (source IN ('ReviewThread', 'ReviewSummary', 'ClosingComment')),
    source_id         bigint      NOT NULL CHECK (source_id > 0),
    scope             text        NOT NULL CHECK (btrim(scope) <> ''),
    decision          text        NOT NULL CHECK (btrim(decision) <> ''),
    rationale         text        NOT NULL CHECK (btrim(rationale) <> ''),
    applies_when      text        NOT NULL CHECK (btrim(applies_when) <> ''),
    recorded_by       text        NOT NULL CHECK (btrim(recorded_by) <> ''),
    recorded_at       timestamptz NOT NULL DEFAULT now(),
    superseded_at     timestamptz,
    superseded_reason text,
    CHECK ((superseded_at IS NULL) = (superseded_reason IS NULL))
);

CREATE UNIQUE INDEX IF NOT EXISTS idx_active_verified_review_decisions_source
    ON verified_review_decisions (repo, pr_number, source, source_id)
    WHERE superseded_at IS NULL;
