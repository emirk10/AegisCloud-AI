"""Paragraph-aware overlapping text chunker for RAG indexing."""

from __future__ import annotations

from dataclasses import dataclass


@dataclass(frozen=True)
class TextChunk:
    chunk_index: int
    content: str
    char_start: int
    char_end: int


def chunk_text(text: str, chunk_size: int = 600, chunk_overlap: int = 100) -> list[TextChunk]:
    if not text or not text.strip():
        return []

    chunk_size = max(100, chunk_size)
    chunk_overlap = max(0, min(chunk_overlap, chunk_size // 2))

    cleaned = text.strip()
    if len(cleaned) <= chunk_size:
        return [TextChunk(chunk_index=0, content=cleaned, char_start=0, char_end=len(cleaned))]

    chunks: list[TextChunk] = []
    start = 0
    idx = 0
    text_len = len(cleaned)

    while start < text_len:
        end = min(start + chunk_size, text_len)

        # Prefer breaking on paragraph, sentence, or whitespace boundary
        if end < text_len:
            window = cleaned[start:end]
            for sep in ("\n\n", "\n", ". ", " "):
                pos = window.rfind(sep)
                if pos >= int(chunk_size * 0.5):
                    end = start + pos + len(sep)
                    break

        segment = cleaned[start:end].strip()
        if segment:
            chunks.append(
                TextChunk(
                    chunk_index=idx,
                    content=segment,
                    char_start=start,
                    char_end=end,
                )
            )
            idx += 1

        if end >= text_len:
            break

        next_start = max(end - chunk_overlap, start + 1)
        start = next_start

    return chunks
