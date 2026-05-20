import { Radar, RadarChart, PolarGrid, PolarAngleAxis, PolarRadiusAxis, ResponsiveContainer } from 'recharts'

interface Props {
  skills: Record<string, number>
  strong?: string[]
  weak?: string[]
}

export function SkillRadar({ skills, strong = [], weak = [] }: Props) {
  const data = Object.entries(skills).map(([skill, value]) => ({
    skill, value,
    tag: strong.includes(skill) ? '★' : weak.includes(skill) ? '·' : '',
  }))

  return (
    <div className="h-72 w-full">
      <ResponsiveContainer>
        <RadarChart data={data} outerRadius="78%">
          <PolarGrid stroke="rgb(40 46 58)" />
          <PolarAngleAxis
            dataKey="skill"
            tick={{ fill: 'rgb(180 190 210)', fontSize: 11 }}
            tickFormatter={(s: string) => {
              const row = data.find(d => d.skill === s)
              return row?.tag ? `${row.tag} ${s}` : s
            }}
          />
          <PolarRadiusAxis domain={[0, 100]} angle={90} tick={false} stroke="rgb(40 46 58)" />
          <Radar
            dataKey="value"
            stroke="rgb(110 170 255)"
            fill="rgb(110 170 255)"
            fillOpacity={0.25}
          />
        </RadarChart>
      </ResponsiveContainer>
    </div>
  )
}
