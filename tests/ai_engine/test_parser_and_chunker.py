import pytest

from aegis_ai.chunker import chunk_text
from aegis_ai.parser import DocumentParseError, extract_text


def test_extract_text_markdown_preserves_turkish_characters() -> None:
    content = "# KVKK Politikası\n\nŞirket içi veri egemenliği ve güvenlik kuralları.\n".encode("utf-8")
    extracted = extract_text("kvkk-policy.md", content)
    assert "KVKK Politikası" in extracted
    assert "veri egemenliği" in extracted


def test_extract_text_rejects_empty_or_unsupported() -> None:
    with pytest.raises(DocumentParseError):
        extract_text("empty.txt", b"")

    with pytest.raises(DocumentParseError):
        extract_text("malware.exe", b"MZ...")


def test_chunk_text_creates_overlapping_chunks() -> None:
    long_text = "\n\n".join(
        [f"Paragraf {i}: AegisCloud AI bulut veri egemenliği ve KVKK uyumluluk mimarisi detayları." for i in range(25)]
    )
    chunks = chunk_text(long_text, chunk_size=300, chunk_overlap=60)

    assert len(chunks) >= 3
    assert [c.chunk_index for c in chunks] == list(range(len(chunks)))
    assert all(len(c.content) <= 320 for c in chunks)
