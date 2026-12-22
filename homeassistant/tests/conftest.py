"""Lets the tests load custom_components from this folder."""

import pytest


@pytest.fixture(autouse=True)
def _custom_integrations(enable_custom_integrations: None) -> None:
    """Allow integrations outside Home Assistant itself."""
