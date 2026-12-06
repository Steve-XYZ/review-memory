CREATE TABLE IF NOT EXISTS pr_discussions (
    pr_repo    text        NOT NULL,
    pr_number  int         NOT NULL,
    source     text        NOT NULL CHECK (source IN ('ReviewSummary', 'ClosingComment')),
    id         bigint      NOT NULL,
    body       text        NOT NULL,
    created_at timestamptz NOT NULL,
    search_vec tsvector GENERATED ALWAYS AS (to_tsvector('english', body)) STORED,
    PRIMARY KEY (pr_repo, pr_number, source, id),
    FOREIGN KEY (pr_repo, pr_number)
        REFERENCES pull_requests (repo, number) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_pr_discussions_fts ON pr_discussions USING gin (search_vec);
