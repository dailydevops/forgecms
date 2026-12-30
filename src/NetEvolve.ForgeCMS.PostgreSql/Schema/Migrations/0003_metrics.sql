-- Aggregated counters only: one row per day and one row per day and page key.
CREATE TABLE IF NOT EXISTS metrics_day (
    day                       date    PRIMARY KEY,
    searches                  bigint  NOT NULL,
    searches_without_results  bigint  NOT NULL
);

CREATE TABLE IF NOT EXISTS metrics_page_view (
    day    date    NOT NULL,
    key    text    NOT NULL,
    views  bigint  NOT NULL,
    PRIMARY KEY (day, key)
)
