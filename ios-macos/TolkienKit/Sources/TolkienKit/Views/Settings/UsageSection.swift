import SwiftUI

/// Usage: this bot's token counter, since reset and all time. Falls back to the totals already on the bot
/// card when the usage endpoint answers nothing.
struct UsageSection: View {
    @ObservedObject var model: BotSettingsModel
    var body: some View {
        SectionBody(section: .usage, model: model) {
            let u = model.usage ?? BotUsage.fromCard(model.bot)
            block("Since reset", u.sinceReset)
            block("All time", u.allTime)
            Faint(model.bot.isChief ? "The chief's bucket is everything no bot spent."
                                    : "Cost is only meaningful on metered brains; subscription and free-tier brains read $0.")
        }
    }
    private func block(_ title: String, _ b: Bucket) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            FieldLabel(title)
            HStack(spacing: 8) {
                StatTile("turns", "\(b.turns)")
                StatTile("tokens", compactCount(b.totalTokens))
                StatTile("est. cost", String(format: "$%.2f", b.estCostUsd))
            }
            Faint("\(b.inputTokens) in · \(b.outputTokens) out" + (b.turnsUsageUnknown > 0 ? " · \(b.turnsUsageUnknown) turn(s) with unknown usage" : ""))
        }
    }
}

extension BotUsage {
    static func fromCard(_ bot: Bot) -> BotUsage {
        var u = BotUsage(.null); u.sinceReset = bot.usageSinceReset; u.allTime = bot.usageAllTime; return u
    }
}
