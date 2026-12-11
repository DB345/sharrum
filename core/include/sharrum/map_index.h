// Province-ID map support: turns the coloured provinces.png into per-pixel province indices.
// Engine-independent so it can be tested without Godot.
#pragma once
#include <cstdint>
#include <string>
#include <vector>

#include "sharrum/world.h"

namespace sharrum {

struct MapIndex {
    int width = 0, height = 0;
    // Per pixel: 0 = sea, 1 = land outside any province, n + 2 = province index n.
    std::vector<uint16_t> cell;
    float lon0 = 0, lon1 = 0, lat0 = 0, lat1 = 0;  // geographic bounds of the image

    static constexpr uint16_t kSea = 0, kWasteland = 1, kFirstProvince = 2;

    int province_at(int x, int y) const {  // -1 when sea, wasteland or out of bounds
        if (x < 0 || y < 0 || x >= width || y >= height) return -1;
        uint16_t c = cell[static_cast<size_t>(y) * width + x];
        return c >= kFirstProvince ? c - kFirstProvince : -1;
    }
};

// Reads definition.csv (id,r,g,b plus an optional "# bounds,lon0,lon1,lat0,lat1" line)
// and maps every pixel of an RGB8 buffer to a province of `world`.
// Pure black (0,0,0) is sea; any colour not in the definitions is wasteland.
// Returns an empty string on success, or an error message.
std::string build_map_index(const World& world, const std::string& definition_csv,
                            const uint8_t* rgb, int width, int height, MapIndex& out);
// The same, from the text of definition.csv instead of its path.
std::string build_map_index_from_text(const World& world, const std::string& definition_text,
                                      const uint8_t* rgb, int width, int height, MapIndex& out);

}  // namespace sharrum
