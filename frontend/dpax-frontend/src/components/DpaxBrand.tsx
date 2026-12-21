import { Box } from "lucide-react"

export function DpaxBrand() {
  return (
    <span className="inline-flex items-center gap-2.5">
      <span className="grid size-9 place-items-center rounded-xl bg-[#20231f] text-[#f5b88e]">
        <Box size={19} aria-hidden="true" />
      </span>
      <span className="text-[21px] font-semibold tracking-[-0.06em]">
        dpax<span className="text-[#b95a31]">.</span>
      </span>
    </span>
  )
}
