# Weatherzone

<a href="https://macro-deck.app/store/dev.neonluminati.weatherzone"><img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png" height="56"></a>

Unofficial Macro Deck 3 plugin for Australian weather. It is not affiliated with Weatherzone or the Bureau of Meteorology.

Locations are limited to Australia. The same package runs on Windows (`win-x64`) and Linux (`linux-x64`). Radar frames are drawn with SkiaSharp so both systems show the same loop, zoom, and lightning heat map.

## What it shows

- A deck widget with the current observation: place name, condition, temperature, and today's high and low.
- A 7-day forecast you can open from the widget.
- An animated local radar. The loop follows the latest Weatherzone radar frames, with zoom (Wide, Local, Close) and a lightning heat-map toggle.

## Where lookups go

Setting up a location sends the postcode or place name you type to:

- [zippopotam.us](https://api.zippopotam.us) for Australian postcode lookups
- [open-meteo.com](https://geocoding-api.open-meteo.com) for place-name search, limited to Australia

Observations, the 7-day forecast, and radar tiles are then loaded from Weatherzone (`weatherzone.com` and `gs.weatherzone.com.au`) for the place you pick.

## Set up a location

1. In Macro Deck, open Integrations and add Weatherzone.
2. Enter a 4-digit Australian postcode, a place name, or both.
3. If more than one place matches, pick the one you want.
4. Add the Weatherzone widget to a deck page.

Changing the location in Integrations updates the readings for that entry. The row title in the Integrations list stays as you named it; use Rename if you want that label to match the new place.

## License

MIT. See [LICENSE](LICENSE).
