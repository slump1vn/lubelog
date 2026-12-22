"""What every entity of the integration shares."""

from __future__ import annotations

from homeassistant.const import CONF_URL
from homeassistant.helpers.device_registry import DeviceEntryType, DeviceInfo
from homeassistant.helpers.update_coordinator import CoordinatorEntity

from .const import DOMAIN
from .coordinator import SoithoCoordinator


class SoithoEntity(CoordinatorEntity[SoithoCoordinator]):
    """An entity of the "Việc nhà" service."""

    _attr_has_entity_name = True

    def __init__(
        self, coordinator: SoithoCoordinator, platform: str, key: str, slug: str
    ) -> None:
        """Set a fixed first entity id, so the ready-made dashboard fits."""
        super().__init__(coordinator)
        entry = coordinator.config_entry
        self._attr_unique_id = f"{entry.entry_id}_{key}"
        self.entity_id = f"{platform}.soitho_{slug}"
        self._attr_device_info = DeviceInfo(
            identifiers={(DOMAIN, entry.entry_id)},
            name="Việc nhà",
            manufacturer="Sói & Thỏ",
            entry_type=DeviceEntryType.SERVICE,
            configuration_url=entry.data[CONF_URL],
        )
