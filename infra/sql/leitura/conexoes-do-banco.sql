-- Quantas conexoes o Postgres aceita ao todo e quantas cada banco esta usando agora.
SELECT name AS ajuste, setting AS valor FROM pg_settings
WHERE name IN ('max_connections', 'superuser_reserved_connections', 'shared_buffers', 'work_mem') ORDER BY name;
SELECT datname AS banco, count(1) AS conexoes FROM pg_stat_activity GROUP BY datname ORDER BY datname;
