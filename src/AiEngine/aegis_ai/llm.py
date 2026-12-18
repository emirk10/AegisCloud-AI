"""Pluggable LLM synthesis layer (Deterministic grounded mode + local Ollama)."""

from __future__ import annotations

from dataclasses import dataclass
import re
from typing import Protocol
import httpx

from aegis_ai.config import Settings


@dataclass(frozen=True)
class RetrievedChunk:
    document_id: str
    file_name: str
    chunk_index: int
    content: str
    score: float


class LlmProvider(Protocol):
    provider_name: str

    def generate_answer(self, question: str, chunks: list[RetrievedChunk]) -> str:
        ...


class DeterministicLlmProvider:
    """Zero-GPU, deterministic, citation-grounded extractive synthesizer for PoC & CI."""

    provider_name = "deterministic"

    def generate_answer(self, question: str, chunks: list[RetrievedChunk]) -> str:
        if not chunks:
            return (
                "Kiracınıza (tenant) ait indekslenmiş dokümanlarda bu soruyla eşleşen bir kayıt bulunamadı."
            )

        q_tokens = set(re.findall(r"[a-zA-Z0-9çğıöşüÇĞİÖŞÜ]{3,}", question.lower()))
        highlights: list[str] = []

        for idx, chunk in enumerate(chunks[:3], start=1):
            sentences = [s.strip() for s in re.split(r"(?<=[.!?])\s+|\n+", chunk.content) if s.strip()]
            if not sentences:
                continue

            # Pick sentence with highest lexical overlap with the question
            best = max(
                sentences,
                key=lambda s: len(q_tokens.intersection(re.findall(r"[a-zA-Z0-9çğıöşüÇĞİÖŞÜ]{3,}", s.lower()))),
            )
            snippet = best if len(best) <= 280 else best[:277].rstrip() + "..."
            highlights.append(f"[{idx}] ({chunk.file_name}, chunk #{chunk.chunk_index}): {snippet}")

        if not highlights:
            return "İlgili doküman parçaları bulundu ancak özetlenecek metin çıkarılamadı."

        return (
            "Yetkili tenant dokümanlarınıza göre ilgili bulgular:\n"
            + "\n".join(highlights)
        )


class OllamaLlmProvider:
    """Local sovereign Ollama LLM provider (never sends data to external third-party APIs)."""

    provider_name = "ollama"

    def __init__(self, base_url: str, model: str, timeout_seconds: float = 45.0) -> None:
        self._base_url = base_url.rstrip("/")
        self._model = model
        self._timeout = timeout_seconds

    def generate_answer(self, question: str, chunks: list[RetrievedChunk]) -> str:
        if not chunks:
            return "Kiracınıza (tenant) ait indekslenmiş dokümanlarda bu soruyla eşleşen bir kayıt bulunamadı."

        context_blocks = [
            f"[Kaynak {idx} | {c.file_name} | chunk #{c.chunk_index}]\n{c.content}"
            for idx, c in enumerate(chunks, start=1)
        ]
        prompt = (
            "Sen AegisCloud AI kurumsal bilgi asistanısın. "
            "SADECE aşağıda verilen maskelenmiş kaynak bağlamını kullanarak kısa, net ve kaynak numaralı ([1], [2]) yanıt ver. "
            "Bağlamda olmayan hiçbir bilgiyi uydurma.\n\n"
            f"BAĞLAM:\n{chr(10).join(context_blocks)}\n\n"
            f"SORU: {question}\n"
            "YANIT:"
        )

        with httpx.Client(timeout=self._timeout) as client:
            resp = client.post(
                f"{self._base_url}/api/generate",
                json={
                    "model": self._model,
                    "prompt": prompt,
                    "stream": False,
                    "options": {"temperature": 0.1},
                },
            )
            resp.raise_for_status()
            payload = resp.json()
            return (payload.get("response") or "").strip() or "Modelden yanıt üretilemedi."


def create_llm_provider(settings: Settings) -> LlmProvider:
    provider = settings.llm_provider.strip().lower()
    if provider == "ollama":
        return OllamaLlmProvider(base_url=settings.ollama_base_url, model=settings.ollama_model)
    return DeterministicLlmProvider()
