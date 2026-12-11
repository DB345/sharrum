#include "sharrum/map_index.h"

#include <fstream>
#include <sstream>
#include <unordered_map>

namespace sharrum {

std::string build_map_index(const World& world, const std::string& definition_csv,
                            const uint8_t* rgb, int width, int height, MapIndex& out) {
    std::ifstream f(definition_csv);
    if (!f) return "cannot open " + definition_csv;

    std::unordered_map<uint32_t, uint16_t> by_colour;  // 0xRRGGBB -> cell value
    std::string line;
    bool header_seen = false;
    while (std::getline(f, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty()) continue;
        if (line.rfind("# bounds,", 0) == 0) {
            std::stringstream ss(line.substr(9));
            char comma;
            ss >> out.lon0 >> comma >> out.lon1 >> comma >> out.lat0 >> comma >> out.lat1;
            continue;
        }
        if (line[0] == '#') continue;
        if (!header_seen) { header_seen = true; continue; }
        std::stringstream ss(line);
        std::string id, r, g, b;
        std::getline(ss, id, ','); std::getline(ss, r, ','); std::getline(ss, g, ','); std::getline(ss, b, ',');
        int p = world.province_index(static_cast<uint32_t>(std::stoul(id)));
        if (p < 0) return "definition.csv: province " + id + " is not in provinces.csv";
        uint32_t key = (std::stoul(r) << 16) | (std::stoul(g) << 8) | std::stoul(b);
        if (by_colour.count(key)) return "definition.csv: colour of province " + id + " is used twice";
        by_colour[key] = static_cast<uint16_t>(p + MapIndex::kFirstProvince);
    }

    out.width = width;
    out.height = height;
    out.cell.assign(static_cast<size_t>(width) * height, MapIndex::kSea);
    for (size_t i = 0; i < out.cell.size(); ++i) {
        const uint8_t* px = rgb + i * 3;
        uint32_t key = (uint32_t(px[0]) << 16) | (uint32_t(px[1]) << 8) | px[2];
        if (key == 0) continue;  // sea
        auto it = by_colour.find(key);
        out.cell[i] = it == by_colour.end() ? MapIndex::kWasteland : it->second;
    }
    return "";
}

}  // namespace sharrum
