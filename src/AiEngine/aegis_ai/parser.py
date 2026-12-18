"""Document text extraction for PDF, Markdown, and TXT files."""

from __future__ import annotations

import io
from pathlib import Path
from pypdf import PdfReader


class DocumentParseError(ValueError):
    """Raised when a document cannot be parsed or yields no extractable text."""


def extract_text(file_name: str, data: bytes) -> str:
    if not data:
        raise DocumentParseError(f"Document '{file_name}' is empty.")

    ext = Path(file_name).suffix.lower()

    if ext == ".pdf":
        text = _extract_pdf(data)
    elif ext in (".md", ".txt"):
        text = _decode_text(data)
    else:
        raise DocumentParseError(f"Unsupported file extension '{ext}' for '{file_name}'.")

    normalized = _normalize_whitespace(text)
    if not normalized:
        raise DocumentParseError(f"No extractable text found in '{file_name}'.")
    return normalized


def _extract_pdf(data: bytes) -> str:
    try:
        reader = PdfReader(io.BytesIO(data))
        pages: list[str] = []
        for idx, page in enumerate(reader.pages):
            page_text = page.extract_text() or ""
            if page_text.strip():
                pages.append(f"[Page {idx + 1}]\n{page_text.strip()}")
        return "\n\n".join(pages)
    except Exception as exc:
        raise DocumentParseError(f"Failed to parse PDF document: {exc}") from exc


def _decode_text(data: bytes) -> str:
    for encoding in ("utf-8-sig", "utf-8", "cp1254", "latin-1"):
        try:
            return data.decode(encoding)
        except UnicodeDecodeError:
            continue
    raise DocumentParseError("Unable to decode text document with supported encodings.")


def _normalize_whitespace(text: str) -> str:
    lines = [line.rstrip() for line in text.replace("\r\n", "\n").replace("\r", "\n").split("\n")]
    cleaned: list[str] = []
    blank_streak = 0
    for line in lines:
        if not line.strip():
            blank_streak += 1
            if blank_streak <= 1:
                cleaned.append("")
        else:
            blank_streak = 0
            cleaned.append(line)
    return "\n".join(cleaned).strip()
