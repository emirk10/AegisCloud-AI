from aegis_ai.pii_redactor import is_valid_luhn, is_valid_tckn, redact_pii


def test_tckn_checksum_validation() -> None:
    # 10000000146 is a mathematically valid synthetic TCKN
    assert is_valid_tckn("10000000146") is True
    assert is_valid_tckn("10000000147") is False
    assert is_valid_tckn("01234567890") is False
    assert is_valid_tckn("12345") is False


def test_luhn_validation() -> None:
    assert is_valid_luhn("4532015112830366") is True
    assert is_valid_luhn("4532015112830367") is False
    assert is_valid_luhn("0000000000000000") is False


def test_redact_pii_masks_all_kvkk_categories_without_false_positives() -> None:
    sample = (
        "Müşteri TCKN: 10000000146, Sipariş Referansı: 98765432100. "
        "IBAN: TR33 0006 1005 1978 6457 8413 26. "
        "Kart: 4532-0151-1283-0366. "
        "Telefon: +90 532 123 45 67 ve 0212 555 44 33. "
        "E-posta: emir.test@kurum.com.tr"
    )

    result = redact_pii(sample)

    assert result.counts == {
        "TCKN": 1,
        "IBAN": 1,
        "CREDIT_CARD": 1,
        "PHONE": 2,
        "EMAIL": 1,
    }
    assert result.total_redacted == 6

    # Raw PII MUST NOT appear anywhere in masked text
    for raw_pii in (
        "10000000146",
        "TR33 0006 1005 1978 6457 8413 26",
        "4532-0151-1283-0366",
        "+90 532 123 45 67",
        "0212 555 44 33",
        "emir.test@kurum.com.tr",
    ):
        assert raw_pii not in result.masked_text

    # Non-PII order reference (fails TCKN checksum) stays intact
    assert "98765432100" in result.masked_text
    assert "[REDACTED_TCKN]" in result.masked_text
    assert "[REDACTED_IBAN]" in result.masked_text
    assert "[REDACTED_CREDIT_CARD]" in result.masked_text
    assert "[REDACTED_PHONE]" in result.masked_text
    assert "[REDACTED_EMAIL]" in result.masked_text
