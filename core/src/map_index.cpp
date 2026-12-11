#include "sharrum/map_index.h"

#include "parse.h"

#include <fstream>
#include <iterator>
#include <unordered_map>

namespace sharrum {

static std::string build_map_index_impl(const World& world, const std::string& text,
                                        const uint8_t* rgb, int width, int height, MapIndex& out) {

    std::unordered_map<uint32_t, uint16_t> by_colour;  // 0xRRGGBB -> cell value
    bool header_seen = false;
    for (std::string line : parse::lines(text)) {
        if (line.empty()) continue;
        if (line.rfind("# bounds,", 0) == 0) {
            auto b = parse::split(line.substr(9), ',');
            if (b.size() < 4) return "definition.csv: bounds line needs lon0,lon1,lat0,lat1";
            out.lon0 = parse::num<float>(b[0]); out.lon1 = parse::num<float>(b[1]);
            out.lat0 = parse::num<float>(b[2]); out.lat1 = parse::num<float>(b[3]);
            continue;
        }
        if (line[0] == '#') continue;
        if (!header_seen) { header_seen = true; continue; }
        auto cols = parse::split(line, ',');
        if (cols.size() < 4) return "definition.csv: expected id,r,g,b in '" + line + "'";
        const std::string &id = cols[0];
        int p = world.province_index(parse::num<uint32_t>(id));
        if (p < 0) return "definition.csv: province " + id + " is not in provinces.csv";
        uint32_t key = (parse::num<uint32_t>(cols[1]) << 16) | (parse::num<uint32_t>(cols[2]) << 8) |
                       parse::num<uint32_t>(cols[3]);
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

std::string build_map_index_from_text(const World& world, const std::string& definition_text,
                                      const uint8_t* rgb, int width, int height, MapIndex& out) {
    try {
        return build_map_index_impl(world, definition_text, rgb, width, height, out);
    } catch (const std::exception& e) {
        return std::string("definition.csv: ") + e.what();
    }
}

std::string build_map_index(const World& world, const std::string& definition_csv,
                            const uint8_t* rgb, int width, int height, MapIndex& out) {
    std::ifstream f(definition_csv, std::ios::binary);
    if (!f) return "cannot open " + definition_csv;
    std::string text((std::istreambuf_iterator<char>(f)), std::istreambuf_iterator<char>());
    return build_map_index_from_text(world, text, rgb, width, height, out);
}

}  // namespace sharrum
