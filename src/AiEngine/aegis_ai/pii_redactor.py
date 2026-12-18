"""KVKK PII Redaction Engine (ADR-002: Privacy-by-Design before embedding).

Detects and masks Turkish & enterprise personally identifiable information:
- TCKN (11-digit Turkish National ID with official checksum validation)
- Turkish IBAN (TR + 24 digits)
- Credit Card numbers (13-19 digits with Luhn checksum validation)
- Turkish GSM / landline phone numbers (+90 / 0090 / 0 prefixes)
- Email addresses
"""

from __future__ import annotations

from dataclasses import dataclass
import re

# Ordered from most specific/longest to avoid substring collisions
_IBAN_PATTERN = re.compile(
    r"\bTR\d{2}(?:[\s-]?\d{4}){5}[\s-]?\d{2}\b",
    re.IGNORECASE,
)
_EMAIL_PATTERN = re.compile(
    r"\b[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}\b"
)
_CARD_CANDIDATE_PATTERN = re.compile(
    r"(?<!\d)(?:\d[\s-]?){13,19}(?!\d)"
)
_TCKN_CANDIDATE_PATTERN = re.compile(
    r"(?<!\d)([1-9]\d{10})(?!\d)"
)
_TR_PHONE_PATTERN = re.compile(
    r"(?<!\d)(?:(?:\+90|0090|0)[\s.-]?)?(?:\(?[2345]\d{2}\)?[\s.-]?\d{3}[\s.-]?\d{2}[\s.-]?\d{2})(?!\d)"
)


@dataclass(frozen=True)
class RedactionResult:
    masked_text: str
    counts: dict[str, int]

    @property
    def total_redacted(self) -> int:
        return sum(self.counts.values())


def is_valid_tckn(value: str) -> bool:
    """Validate Turkish National ID (TC Kimlik Numarası) using the official checksum."""
    if len(value) != 11 or not value.isdigit() or value[0] == "0":
        return False
    digits = [int(ch) for ch in value]
    odd_sum = sum(digits[0:9:2])   # 1st, 3rd, 5th, 7th, 9th
    even_sum = sum(digits[1:8:2])  # 2nd, 4th, 6th, 8th
    tenth = ((odd_sum * 7) - even_sum) % 10
    if tenth != digits[9]:
        return False
    eleventh = sum(digits[:10]) % 10
    return eleventh == digits[10]


def is_valid_luhn(digits_only: str) -> bool:
    """Validate credit card number via Luhn algorithm to eliminate false positives."""
    if not digits_only.isdigit() or not (13 <= len(digits_only) <= 19):
        return False
    # Reject trivial repeated sequences like 0000000000000000
    if len(set(digits_only)) == 1:
        return False
    total = 0
    reverse_digits = digits_only[::-1]
    for idx, ch in enumerate(reverse_digits):
        n = int(ch)
        if idx % 2 == 1:
            n *= 2
            if n > 9:
                n -= 9
        total += n
    return total % 10 == 0


def redact_pii(text: str) -> RedactionResult:
    """Mask all supported KVKK PII categories before chunking and vectorization."""
    counts: dict[str, int] = {
        "TCKN": 0,
        "IBAN": 0,
        "CREDIT_CARD": 0,
        "PHONE": 0,
        "EMAIL": 0,
    }

    if not text:
        return RedactionResult(masked_text="", counts=counts)

    masked = text

    # 1. Turkish IBAN (26 chars: TR + 24 digits)
    def _replace_iban(match: re.Match[str]) -> str:
        compact = re.sub(r"[\s-]", "", match.group(0))
        if len(compact) == 26:
            counts["IBAN"] += 1
            return "[REDACTED_IBAN]"
        return match.group(0)

    masked = _IBAN_PATTERN.sub(_replace_iban, masked)

    # 2. Email addresses
    def _replace_email(match: re.Match[str]) -> str:
        counts["EMAIL"] += 1
        return "[REDACTED_EMAIL]"

    masked = _EMAIL_PATTERN.sub(_replace_email, masked)

    # 3. Credit card numbers (Luhn validated)
    def _replace_card(match: re.Match[str]) -> str:
        raw = match.group(0)
        digits = re.sub(r"[\s-]", "", raw)
        if is_valid_luhn(digits):
            counts["CREDIT_CARD"] += 1
            return "[REDACTED_CREDIT_CARD]"
        return raw

    masked = _CARD_CANDIDATE_PATTERN.sub(_replace_card, masked)

    # 4. TCKN (official checksum validated)
    def _replace_tckn(match: re.Match[str]) -> str:
        candidate = match.group(1)
        if is_valid_tckn(candidate):
            counts["TCKN"] += 1
            return "[REDACTED_TCKN]"
        return candidate

    masked = _TCKN_CANDIDATE_PATTERN.sub(_replace_tckn, masked)

    # 5. Turkish phone / GSM numbers
    def _replace_phone(match: re.Match[str]) -> str:
        raw = match.group(0)
        digits = re.sub(r"\D", "", raw)
        # Valid Turkish phone lengths: 10 (5xx...), 11 (05xx...), 12 (905xx...), 14 (00905xx...)
        if len(digits) in (10, 11, 12, 14):
            counts["PHONE"] += 1
            return "[REDACTED_PHONE]"
        return raw

    masked = _TR_PHONE_PATTERN.sub(_replace_phone, masked)

    return RedactionResult(masked_text=masked, counts=counts)
