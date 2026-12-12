import { SiteHeader } from "@/components/SiteHeader"
import { HomeSections } from "@/features/home/HomeSections"
import { PackageHero } from "@/features/home/PackageHero"

export default function App() {
  return (
    <main className="min-h-screen overflow-hidden bg-[#f7f6f2] text-[#20231f]">
      <SiteHeader />
      <PackageHero />
      <HomeSections />
    </main>
  )
}
