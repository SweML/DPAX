import { useState } from "react"
import {
  ArrowDownToLine,
  Check,
  ExternalLink,
  Package,
  ShieldCheck,
  Terminal,
} from "lucide-react"

export function HomeSections() {
  const [copied, setCopied] = useState(false)

  async function copyCommand() {
    await navigator.clipboard.writeText("npm install @dpax/core")
    setCopied(true)
    window.setTimeout(() => setCopied(false), 1800)
  }

  return (
    <>
      <section id="explore" className="border-y border-[#e8e6df] bg-[#eeede7]">
        <div className="mx-auto grid max-w-[1320px] gap-8 px-6 py-7 sm:grid-cols-3 lg:px-10">
          <div className="flex items-center gap-3">
            <span className="grid size-9 place-items-center rounded-xl bg-white text-[#c5784e]">
              <Package size={17} />
            </span>
            <div>
              <div className="text-[17px] font-semibold tracking-[-.04em]">
                12,400<span className="text-[#df8154]">+</span>
              </div>
              <div className="text-[11px] text-[#85877f]">
                packages and growing
              </div>
            </div>
          </div>
          <div className="flex items-center gap-3">
            <span className="grid size-9 place-items-center rounded-xl bg-white text-[#6b8790]">
              <ArrowDownToLine size={17} />
            </span>
            <div>
              <div className="text-[17px] font-semibold tracking-[-.04em]">
                2.1M
              </div>
              <div className="text-[11px] text-[#85877f]">
                downloads this month
              </div>
            </div>
          </div>
          <div className="flex items-center gap-3">
            <span className="grid size-9 place-items-center rounded-xl bg-white text-[#71825d]">
              <ShieldCheck size={17} />
            </span>
            <div>
              <div className="text-[17px] font-semibold tracking-[-.04em]">
                Built for trust
              </div>
              <div className="text-[11px] text-[#85877f]">
                Clear versions. Reliable installs.
              </div>
            </div>
          </div>
        </div>
      </section>

      <section
        id="how-it-works"
        className="mx-auto grid max-w-[1320px] gap-8 px-6 py-16 lg:grid-cols-[1fr_auto] lg:items-center lg:px-10 lg:py-20"
      >
        <div>
          <p className="text-[10px] font-semibold tracking-[.16em] text-[#c57a53] uppercase">
            A good place to begin
          </p>
          <h2 className="mt-3 text-3xl font-medium tracking-[-.06em] sm:text-4xl">
            One command. Back to building.
          </h2>
          <p className="mt-3 max-w-lg text-sm leading-6 text-[#797b73]">
            Find the tool you need, install it in seconds, and get on with the
            part you love.
          </p>
        </div>
        <button
          onClick={copyCommand}
          className="flex min-h-[58px] items-center gap-3 rounded-2xl border border-[#e5e2da] bg-white px-4 text-left shadow-sm transition hover:border-[#d8b49f]"
        >
          <span className="grid size-8 place-items-center rounded-lg bg-[#f6f1eb] text-[#c5784e]">
            <Terminal size={16} />
          </span>
          <code className="font-mono text-[13px] text-[#43453f]">
            npm install @dpax/core
          </code>
          <span className="ml-4 border-l border-[#ece9e2] pl-3 text-[#96978f]">
            {copied ? (
              <Check size={15} className="text-[#70835e]" />
            ) : (
              <ExternalLink size={14} />
            )}
          </span>
        </button>
      </section>

      <footer
        id="docs"
        className="mx-auto flex max-w-[1320px] flex-col gap-3 border-t border-[#e7e5df] px-6 py-6 text-[11px] text-[#92938c] sm:flex-row sm:items-center sm:justify-between lg:px-10"
      >
        <span>© 2026 Dpax. Made for the builders.</span>
        <div className="flex items-center gap-5">
          <a className="hover:text-[#343630]" href="#docs">
            Documentation
          </a>
          <a className="hover:text-[#343630]" href="#docs">
            Status
          </a>
          <a
            className="inline-flex items-center gap-1 hover:text-[#343630]"
            href="#docs"
          >
            Get in touch <ExternalLink size={11} />
          </a>
        </div>
      </footer>
    </>
  )
}
