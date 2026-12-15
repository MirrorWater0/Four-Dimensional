const float ARRIVAL_HIT = 0.32;

// Cross the empty sky quickly, reserving roughly half the flight for the figure.
float arrival_head(float phase) {
    float remaining = max(1.0 - phase / ARRIVAL_HIT, 0.0);
    float cube = remaining * remaining * remaining;
    return 1.65 * remaining + 3.35 * cube * cube;
}
