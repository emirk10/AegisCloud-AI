"""Pluggable 384-dimensional text embedding layer.

Supports:
- DeterministicHashEmbedder: zero-download, fast CPU 384-dim feature-hashed embedding
  using Turkish-aware Unicode normalization + unigrams + char trigrams. Ideal for
  deterministic CI, local PoC, and sub-millisecond vector indexing/search.
- SentenceTransformerEmbedder: optional local dense transformer model
  (e.g. sentence-transformers/all-MiniLM-L6-v2) when installed.
"""

from __future__ import annotations

import hashlib
import math
import re
from typing import Protocol

from aegis_ai.config import Settings

_TOKEN_RE = re.compile(r"[a-zA-Z0-9çğıöşüÇĞİÖŞÜ_]+")

# Turkish-friendly lowercase folding
_TR_LOWER_MAP = str.maketrans({"İ": "i", "I": "ı", "Ş": "ş", "Ğ": "ğ", "Ü": "ü", "Ö": "ö", "Ç": "ç"})


class Embedder(Protocol):
    dimensions: int

    def embed(self, text: str) -> list[float]:
        ...

    def embed_batch(self, texts: list[str]) -> list[list[float]]:
        ...


class DeterministicHashEmbedder:
    """Fast, deterministic 384-dim L2-normalized signed feature-hashing embedder."""

    def __init__(self, dimensions: int = 384) -> None:
        self.dimensions = dimensions

    def embed(self, text: str) -> list[float]:
        vec = [0.0] * self.dimensions
        normalized = text.translate(_TR_LOWER_MAP).lower()
        tokens = _TOKEN_RE.findall(normalized)

        if not tokens:
            return vec

        features: list[tuple[str, float]] = []
        for token in tokens:
            if len(token) < 2:
                continue
            # Higher weight for whole words
            features.append((f"w:{token}", 2.0))
            # Stem prefix (helps Turkish agglutinative suffixes match root words!)
            if len(token) >= 5:
                features.append((f"p:{token[:5]}", 1.5))
            # Character 3-grams for morphological/typo resilience
            if len(token) >= 3:
                for i in range(len(token) - 2):
                    features.append((f"g:{token[i:i+3]}", 0.5))

        # Word bigrams for phrase matching
        for i in range(len(tokens) - 1):
            features.append((f"b:{tokens[i]}_{tokens[i+1]}", 1.5))

        for feat, weight in features:
            digest = hashlib.blake2b(feat.encode("utf-8"), digest_size=8).digest()
            bucket = int.from_bytes(digest[:4], "little") % self.dimensions
            sign = 1.0 if (digest[4] & 1) == 0 else -1.0
            vec[bucket] += sign * weight

        norm = math.sqrt(sum(v * v for v in vec))
        if norm > 0.0:
            inv = 1.0 / norm
            vec = [round(v * inv, 6) for v in vec]

        return vec

    def embed_batch(self, texts: list[str]) -> list[list[float]]:
        return [self.embed(t) for t in texts]


class SentenceTransformerEmbedder:
    """Optional dense embedding provider using local SentenceTransformers."""

    def __init__(self, model_name: str, dimensions: int = 384) -> None:
        from sentence_transformers import SentenceTransformer  # type: ignore

        self._model = SentenceTransformer(model_name)
        self.dimensions = dimensions

    def embed(self, text: str) -> list[float]:
        return self.embed_batch([text])[0]

    def embed_batch(self, texts: list[str]) -> list[list[float]]:
        if not texts:
            return []
        vectors = self._model.encode(texts, normalize_embeddings=True)
        return [v.tolist()[: self.dimensions] for v in vectors]


def create_embedder(settings: Settings) -> Embedder:
    provider = settings.embedding_provider.strip().lower()
    if provider == "sentence_transformers":
        return SentenceTransformerEmbedder(settings.embedding_model, settings.embedding_dimensions)
    return DeterministicHashEmbedder(dimensions=settings.embedding_dimensions)


def format_pgvector(embedding: list[float]) -> str:
    """Format float vector as pgvector literal: '[0.1,0.2,...]'."""
    return "[" + ",".join(f"{v:.6f}" for v in embedding) + "]"
