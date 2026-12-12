import { useState } from "react"
import {
  ArrowDownToLine,
  ArrowRight,
  ArrowUpRight,
  Check,
  Command,
  Package,
  Search,
  ShieldCheck,
  Sparkles,
} from "lucide-react"
import { Button } from "@/components/ui/button"

const packages = [
  {
    name: "dpax/core",
    version: "2.4.1",
    description: "The essentials for every Dpax project.",
    color: "peach",
    downloads: "12.8k",
  },
  {
    name: "type-safe-env",
    version: "1.8.0",
    description: "Environment variables, with guardrails.",
    color: "blue",
    downloads: "8.2k",
  },
  {
    name: "tiny-cache",
    version: "0.9.3",
    description: "A small cache with a long memory.",
    color: "green",
    downloads: "6.4k",
  },
]

export function PackageHero() {
  const [query, setQuery] = useState("")
  const filteredPackages = packages.filter((pkg) =>
    [pkg.name, pkg.description]
      .join(" ")
      .toLowerCase()
      .includes(query.toLowerCase())
  )

  return (
    <section
      id="home"
      className="relative mx-auto grid max-w-[1320px] items-center gap-12 px-6 pt-[72px] pb-20 lg:min-h-[590px] lg:grid-cols-[1.05fr_.95fr] lg:px-10 lg:pt-14 lg:pb-24"
    >
      <div className="pointer-events-none absolute top-20 -left-48 size-[480px] rounded-full bg-[#f2d8c8]/30 blur-[90px]" />
      <div className="relative z-10 max-w-[570px]">
        <div className="mb-7 inline-flex items-center gap-2 rounded-full border border-[#e9d8ca] bg-[#fffaf5] px-3 py-1.5 text-[11px] font-semibold tracking-[.02em] text-[#9b6546]">
          <Sparkles size={13} /> A calmer home for your packages{" "}
          <ArrowRight size={13} />
        </div>
        <h1 className="font-heading text-[clamp(3.4rem,7vw,5.9rem)] leading-[.99] font-medium tracking-[-.075em]">
          Good code
          <br />
          travels{" "}
          <span className="relative inline-block text-[#df8154]">
            further.
            <svg
              className="absolute -bottom-2 left-0 w-full"
              viewBox="0 0 260 12"
              fill="none"
              aria-hidden="true"
            >
              <path
                d="M3 8C67 2 172 1 257 6"
                stroke="#E9A17A"
                strokeWidth="3"
                strokeLinecap="round"
              />
            </svg>
          </span>
        </h1>
        <p className="mt-7 max-w-[440px] text-[16px] leading-7 text-[#73756e]">
          Publish, discover, and keep track of the building blocks behind your
          next great idea.
        </p>
        <div className="mt-8 flex flex-wrap items-center gap-3">
          <Button className="h-11 rounded-full bg-[#df8154] px-5 text-white hover:bg-[#ca7045]">
            Explore packages <ArrowRight size={15} />
          </Button>
          <Button
            variant="outline"
            className="h-11 rounded-full border-[#dedbd4] bg-transparent px-5 text-[#3d403a] hover:bg-white"
          >
            Publish a package <ArrowUpRight size={15} />
          </Button>
        </div>
        <div className="mt-9 flex items-center gap-3 text-xs text-[#81837c]">
          <div className="flex -space-x-2">
            <span className="grid size-7 place-items-center rounded-full border-2 border-[#f7f6f2] bg-[#cfdbca] text-[9px] font-bold text-[#42513c]">
              AM
            </span>
            <span className="grid size-7 place-items-center rounded-full border-2 border-[#f7f6f2] bg-[#eed3ae] text-[9px] font-bold text-[#745735]">
              KL
            </span>
            <span className="grid size-7 place-items-center rounded-full border-2 border-[#f7f6f2] bg-[#d7d2e8] text-[9px] font-bold text-[#554d70]">
              RS
            </span>
          </div>
          <span>Made for the people who make things.</span>
        </div>
      </div>

      <div className="relative mx-auto w-full max-w-[510px] lg:ml-auto">
        <div className="absolute -top-8 -right-7 size-24 rounded-full border border-[#e9e3da]" />
        <div className="absolute -top-3 -right-2 size-2 rounded-full bg-[#e89b70]" />
        <div className="relative rounded-[26px] border border-[#e7e4dc] bg-white p-5 shadow-[0_24px_70px_-35px_rgba(47,43,35,.28)] sm:p-6">
          <div className="flex items-center justify-between">
            <div>
              <div className="text-[10px] font-semibold tracking-[.13em] text-[#a2a39d] uppercase">
                Your next dependency
              </div>
              <div className="mt-1 text-[17px] font-semibold tracking-[-.04em]">
                Start with something good.
              </div>
            </div>
            <span className="grid size-9 place-items-center rounded-xl bg-[#f8f2ed] text-[#d48055]">
              <Search size={17} />
            </span>
          </div>
          <label className="mt-5 flex h-11 items-center gap-2.5 rounded-xl border border-[#e8e6e0] bg-[#fbfaf8] px-3.5 text-[#999b94]">
            <Search size={15} />
            <input
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Search packages..."
              className="min-w-0 flex-1 bg-transparent text-[13px] text-[#343630] outline-none placeholder:text-[#a3a49e]"
            />
            <kbd className="hidden rounded-md border border-[#e6e4de] bg-white px-1.5 py-0.5 text-[10px] sm:inline-flex">
              <Command size={10} /> K
            </kbd>
          </label>
          <div className="mt-4 space-y-1">
            {filteredPackages.map((pkg) => (
              <div
                key={pkg.name}
                className="group flex items-center gap-3 rounded-xl px-2 py-3 transition-colors hover:bg-[#faf9f6]"
              >
                <span
                  className={`grid size-10 shrink-0 place-items-center rounded-[13px] ${pkg.color === "peach" ? "bg-[#f8e7dc] text-[#c6784e]" : pkg.color === "blue" ? "bg-[#e4edf0] text-[#5b8190]" : "bg-[#e9eee2] text-[#71825d]"}`}
                >
                  <Package size={18} strokeWidth={1.8} />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2">
                    <span className="truncate text-[13px] font-semibold tracking-[-.02em]">
                      {pkg.name}
                    </span>
                    <span className="rounded-md bg-[#f3f2ee] px-1.5 py-0.5 font-mono text-[9px] text-[#8a8b83]">
                      v{pkg.version}
                    </span>
                  </div>
                  <p className="mt-1 truncate text-[11px] text-[#92938c]">
                    {pkg.description}
                  </p>
                </div>
                <span className="hidden items-center gap-1 text-[10px] text-[#92938c] sm:flex">
                  <ArrowDownToLine size={12} /> {pkg.downloads}
                </span>
                <ArrowUpRight
                  size={14}
                  className="text-[#c0c0ba] transition-transform group-hover:translate-x-0.5 group-hover:-translate-y-0.5"
                />
              </div>
            ))}
            {filteredPackages.length === 0 && (
              <div className="px-3 py-8 text-center text-sm text-[#92938c]">
                No packages found. Try another search.
              </div>
            )}
          </div>
          <div className="mt-3 flex items-center justify-between border-t border-[#efede8] pt-4">
            <span className="text-[11px] text-[#8a8c85]">
              A little inspiration goes a long way.
            </span>
            <a
              href="#explore"
              className="inline-flex items-center gap-1 text-[11px] font-semibold text-[#c9764d]"
            >
              Browse all <ArrowRight size={12} />
            </a>
          </div>
        </div>
        <div className="absolute -bottom-5 -left-5 hidden items-center gap-2.5 rounded-2xl border border-[#e7e4dc] bg-white px-3.5 py-3 shadow-lg shadow-black/5 sm:flex">
          <span className="grid size-8 place-items-center rounded-full bg-[#eaf0e4] text-[#70835e]">
            <ShieldCheck size={16} />
          </span>
          <span>
            <span className="block text-[11px] font-semibold">
              Every version, accounted for
            </span>
            <span className="mt-0.5 block text-[10px] text-[#92938c]">
              Reliable by design
            </span>
          </span>
          <Check size={14} className="ml-2 text-[#7a9467]" />
        </div>
      </div>
    </section>
  )
}
