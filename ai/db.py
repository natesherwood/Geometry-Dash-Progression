"""asyncpg connection pool + helpers.

The agent service is read-only against the catalog + user-tracking tables and
writes only to `llm_calls`. The C# API owns all other writes.
"""
from __future__ import annotations

import os
from contextlib import asynccontextmanager
from typing import Optional

import asyncpg

DEFAULT_DB = "postgresql://postgres:postgres@localhost:5432/gdcoach"


class Db:
    _pool: Optional[asyncpg.Pool] = None

    @classmethod
    async def connect(cls) -> asyncpg.Pool:
        if cls._pool is None:
            dsn = os.environ.get("DATABASE_URL", DEFAULT_DB)
            cls._pool = await asyncpg.create_pool(dsn=dsn, min_size=1, max_size=4)
        return cls._pool

    @classmethod
    async def close(cls) -> None:
        if cls._pool is not None:
            await cls._pool.close()
            cls._pool = None


@asynccontextmanager
async def acquire():
    pool = await Db.connect()
    async with pool.acquire() as conn:
        yield conn
