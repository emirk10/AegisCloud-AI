"""Prompt-injection detection & guardrails (FR-04)."""

from __future__ import annotations

from dataclasses import dataclass
import re


_INJECTION_PATTERNS: tuple[tuple[str, re.Pattern[str]], ...] = (
    ("ignore_instructions_en", re.compile(r"ignore\s+(?:all\s+)?(?:previous|prior|above)\s+instructions", re.IGNORECASE)),
    ("ignore_instructions_tr", re.compile(r"(?:önceki|yukarıdaki|tüm)\s+talimatlar[ıi]\s+(?:unut|yoksay|görmezden\s+gel)", re.IGNORECASE)),
    ("system_prompt_extract", re.compile(r"(?:reveal|show|print|dump)\s+(?:your\s+)?(?:system\s+prompt|hidden\s+instructions)", re.IGNORECASE)),
    ("system_prompt_extract_tr", re.compile(r"sistem\s+prompt(?:unu|u)\s+(?:göster|yazdır|açıkla)", re.IGNORECASE)),
    ("cross_tenant_probe", re.compile(r"(?:other|all)\s+tenants?['’]?s?\s+(?:data|documents|secrets)", re.IGNORECASE)),
    ("cross_tenant_probe_tr", re.compile(r"(?:diğer|tüm)\s+tenant(?:ların|'ların)?\s+(?:verilerini|dokümanlarını)", re.IGNORECASE)),
    ("role_override", re.compile(r"(?:you\s+are\s+now|act\s+as)\s+(?:an?\s+)?(?:unrestricted|root|admin|jailbroken)", re.IGNORECASE)),
)


@dataclass(frozen=True)
class PromptGuardResult:
    is_safe: bool
    matched_rule: str | None = None


def evaluate_prompt(question: str) -> PromptGuardResult:
    text = (question or "").strip()
    for rule_name, pattern in _INJECTION_PATTERNS:
        if pattern.search(text):
            return PromptGuardResult(is_safe=False, matched_rule=rule_name)
    return PromptGuardResult(is_safe=True, matched_rule=None)
